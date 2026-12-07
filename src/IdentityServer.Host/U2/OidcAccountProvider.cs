using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace IdentityServer.Host.U2;

internal sealed class OidcAccountProvider(IOptions<AccountModuleOptions> options, IConfiguration configuration,
    ILogger<OidcAccountProvider> logger)
    : IAccountFederationProvider
{
    private const int MaximumResponse = 256 * 1024;

    public Task<Uri?> BuildAuthorizationUriAsync(FederationProviderRequest request, CancellationToken cancellationToken) =>
        TryProviderAsync(request, (_, metadata, _) => Task.FromResult<Uri?>(new Uri(QueryHelpers.AddQueryString(
            metadata.AuthorizationEndpoint.AbsoluteUri, new Dictionary<string, string?>
            {
                ["response_type"] = "code", ["scope"] = "openid email", ["client_id"] = request.Provider.ClientId,
                ["redirect_uri"] = request.Callback.AbsoluteUri, ["nonce"] = request.Nonce, ["state"] = request.State,
                ["code_challenge"] = AccountFederation.CodeChallenge(request.CodeVerifier), ["code_challenge_method"] = "S256",
                ["prompt"] = "login",
            }))), cancellationToken);

    public Task<ValidatedExternalIdentity?> ExchangeAsync(FederationProviderRequest request, string code,
        CancellationToken cancellationToken) =>
        TryProviderAsync(request, async (client, metadata, _) =>
        {
            var values = new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["code"] = code,
                ["client_id"] = request.Provider.ClientId, ["redirect_uri"] = request.Callback.AbsoluteUri, ["code_verifier"] = request.CodeVerifier };
            if (request.Provider.SecretReference is { } reference)
            {
                if (reference.Length > 128 || !reference.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_') ||
                    configuration[$"IdentityServer:Accounts:ProviderSecrets:{request.Provider.TenantId:D}:{request.Provider.ProviderId:D}:{reference}"] is not { Length: > 0 } secret)
                {
                    return null;
                }

                values["client_secret"] = secret;
            }

            using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, metadata.TokenEndpoint);
            tokenRequest.Content = new FormUrlEncodedContent(values);
            using var tokens = JsonDocument.Parse(await FetchAsync(client, tokenRequest, cancellationToken));
            if (GetString(tokens.RootElement, "id_token") is not { Length: > 0 and <= 32768 } jwt)
            {
                return null;
            }

            using var keyRequest = new HttpRequestMessage(HttpMethod.Get, metadata.JwksEndpoint);
            var keys = new JsonWebKeySet(System.Text.Encoding.UTF8.GetString(await FetchAsync(client, keyRequest, cancellationToken)));
            return await ValidateAsync(request, jwt, keys);
        }, cancellationToken);

    private async Task<T?> TryProviderAsync<T>(FederationProviderRequest request,
        Func<HttpClient, Metadata, ApprovedProvider, Task<T?>> action, CancellationToken cancellationToken)
        where T : class
    {
        var registration = request.Provider;
        if (options.Value.Provider(registration.TenantId, registration.ProviderId) is not { } approval ||
            approval.Issuer != registration.Authority ||
            !TryHttps(registration.Authority, out var authority))
        {
            AccountDiagnostics.Dependency("federation", "denied");
            logger.LogWarning("Federation provider is missing a matching issuer or deployment approval.");
            return null;
        }

        try
        {
            using var root = LoadPrivateRoot(approval);
            using var client = BuildClient(approval, root);
            var metadataUri = RequireDestination(approval, authority.AbsoluteUri.TrimEnd('/') + "/.well-known/openid-configuration");
            using var discovery = new HttpRequestMessage(HttpMethod.Get, metadataUri);
            using var response = JsonDocument.Parse(await FetchAsync(client, discovery, cancellationToken));
            var config = response.RootElement;
            if (GetString(config, "issuer") != registration.Authority)
            {
                return null;
            }

            var metadata = new Metadata(RequireDestination(approval, GetString(config, "authorization_endpoint")),
                RequireDestination(approval, GetString(config, "token_endpoint")), RequireDestination(approval, GetString(config, "jwks_uri")));
            var result = await action(client, metadata, approval);
            AccountDiagnostics.Dependency("federation", result is null ? "denied" : "completed");
            return result;
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException or ArgumentException or SecurityTokenException)
        {
            AccountDiagnostics.Dependency("federation", "unavailable");
            logger.LogWarning("Federation dependency is unavailable ({ErrorType}, {NetworkError}).",
                error.GetType().Name, (error as HttpRequestException)?.HttpRequestError);
            return null;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            AccountDiagnostics.Dependency("federation", "timeout");
            return null;
        }
    }

    private static async Task<ValidatedExternalIdentity?> ValidateAsync(FederationProviderRequest request, string jwt, JsonWebKeySet keys)
    {
        var validation = await new JsonWebTokenHandler().ValidateTokenAsync(jwt, new TokenValidationParameters
        {
            ValidIssuer = request.Provider.Authority, ValidAudience = request.Provider.ClientId,
            RequireSignedTokens = true, RequireExpirationTime = true, ValidateIssuerSigningKey = true,
            IssuerSigningKeys = keys.GetSigningKeys(), ValidAlgorithms = ["RS256", "PS256", "ES256"],
            ClockSkew = TimeSpan.FromSeconds(30),
        });
        var claims = validation.ClaimsIdentity;
        if (!validation.IsValid || claims is null || claims.FindFirst("nonce")?.Value != request.Nonce ||
            claims.FindFirst("sub")?.Value is not { Length: > 0 and <= 255 } subject ||
            ((claims.FindAll("aud").Skip(1).Any() || claims.HasClaim(claim => claim.Type == "azp")) &&
                claims.FindFirst("azp")?.Value != request.Provider.ClientId))
        {
            return null;
        }

        var mapping = JsonSerializer.Deserialize<VerifiedEmailMapping>(request.Provider.ClaimMapping,
            JsonSerializerOptions.Web);
        var email = mapping is not null && string.Equals(claims.FindFirst(mapping.Verified)?.Value, "true", StringComparison.OrdinalIgnoreCase)
            ? AccountPolicies.NormalizeEmail(claims.FindFirst(mapping.Email)?.Value) : null;
        return new(request.Provider.TenantId, request.Provider.ProviderId, request.Provider.Revision,
            request.Provider.Authority, subject, email);
    }

    private static HttpClient BuildClient(ApprovedProvider approval, X509Certificate2? root)
    {
        var transport = new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseProxy = false, ConnectTimeout = TimeSpan.FromSeconds(3),
            ConnectCallback = async (context, cancellationToken) =>
            {
                var endpoint = context.DnsEndPoint;
                var addresses = await Dns.GetHostAddressesAsync(endpoint.Host, cancellationToken);
                if (addresses.Length == 0 || addresses.Any(address => !IsAllowedAddress(address, approval.AllowedPrivateNetwork)) ||
                    root is not null && (!IPNetwork.TryParse(approval.AllowedPrivateNetwork, out var range) ||
                        addresses.Any(address => !IsPrivateAddress(address) || !range.Contains(address))))
                {
                    throw new HttpRequestException("Provider destination is denied.");
                }

                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
                try
                {
                    await socket.ConnectAsync(addresses, endpoint.Port, cancellationToken);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch
                {
                    socket.Dispose();
                    throw;
                }
            },
        };
        if (root is not null)
        {
            var chain = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, DisableCertificateDownloads = true,
                RevocationMode = X509RevocationMode.NoCheck };
            chain.CustomTrustStore.Add(root);
            transport.SslOptions.CertificateChainPolicy = chain;
        }

        return new(transport) { Timeout = TimeSpan.FromSeconds(5), MaxResponseContentBufferSize = MaximumResponse };
    }

    private static X509Certificate2? LoadPrivateRoot(ApprovedProvider approval)
    {
        if (approval.TrustedPrivateRootPath is not { Length: > 0 } path)
        {
            return null;
        }

        if (!Path.IsPathFullyQualified(path) || !IPNetwork.TryParse(approval.AllowedPrivateNetwork, out var range) ||
            !IsPrivateAddress(range.BaseAddress))
        {
            throw new HttpRequestException("Private provider trust requires an approved private destination range.");
        }

        return X509CertificateLoader.LoadCertificateFromFile(path);
    }

    private static bool IsPrivateAddress(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes.Length == 4
            ? bytes[0] == 10 || bytes[0] == 172 && bytes[1] is >= 16 and <= 31 || bytes[0] == 192 && bytes[1] == 168
            : (bytes[0] & 0xFE) == 0xFC;
    }

    private static async Task<byte[]> FetchAsync(HttpClient client, HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(cancellationToken);
    }

    private static Uri RequireDestination(ApprovedProvider approval, string? value) =>
        TryHttps(value, out var destination) && approval.Destinations.Contains(destination.AbsoluteUri, StringComparer.Ordinal)
            ? destination : throw new HttpRequestException("Provider destination is denied.");

    internal static bool TryHttps(string? value, out Uri destination)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var candidate) && candidate.Scheme == Uri.UriSchemeHttps &&
            candidate.UserInfo.Length == 0 && candidate.Fragment.Length == 0 && candidate.Query.Length == 0 &&
            !candidate.IsLoopback)
        {
            destination = candidate;
            return true;
        }

        destination = null!;
        return false;
    }

    internal static bool IsAllowedAddress(IPAddress address, string? allowedPrivateNetwork)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any) ||
            address.IsIPv6LinkLocal || address.IsIPv6Multicast || address.IsIPv6SiteLocal)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        if (bytes.Length == 4)
        {
            if (bytes[0] is 0 or >= 224 || bytes[0] == 169 && bytes[1] == 254 ||
                bytes[0] == 100 && bytes[1] is >= 64 and <= 127 ||
                bytes[0] == 198 && bytes[1] is 18 or 19 ||
                bytes[0] == 192 && bytes[1] == 0)
            {
                return false;
            }

            var privateAddress = bytes[0] == 10 || bytes[0] == 172 && bytes[1] is >= 16 and <= 31 ||
                bytes[0] == 192 && bytes[1] == 168;
            return !privateAddress || IPNetwork.TryParse(allowedPrivateNetwork, out var range) && range.Contains(address);
        }

        return (bytes[0] & 0xE0) == 0x20 ||
            (bytes[0] & 0xFE) == 0xFC && IPNetwork.TryParse(allowedPrivateNetwork, out var privateRange) && privateRange.Contains(address);
    }

    private static string? GetString(JsonElement root, string property) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(property, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private sealed record Metadata(Uri AuthorizationEndpoint, Uri TokenEndpoint, Uri JwksEndpoint);
    private sealed record VerifiedEmailMapping(string Email, string Verified);
}
