using System.Text.Json;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal sealed class ClientAssertionAuthentication(
    IssuerSettings settings, TenantBinding binding, IClientAssertionReplayStore replay, TimeProvider clock)
    : IOpenIddictServerHandler<ValidateTokenContext>,
      IOpenIddictServerHandler<ProcessAuthenticationContext>
{
    private static readonly TimeSpan MaximumLifetime = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromSeconds(5);

    public ValueTask HandleAsync(ValidateTokenContext context)
    {
        if (context.ValidTokenTypes.Count != 1 || !context.ValidTokenTypes.Contains(TokenTypeIdentifiers.Private.ClientAssertion))
        {
            return default;
        }

        var path = context.EndpointType switch
        {
            OpenIddictServerEndpointType.Token => "/connect/token",
            OpenIddictServerEndpointType.PushedAuthorization => "/connect/par",
            OpenIddictServerEndpointType.Introspection => "/connect/introspect",
            OpenIddictServerEndpointType.Revocation => "/connect/revoke",
            _ => null,
        };
        if (path is null || binding.TenantId is null || context.TokenValidationParameters is not { } validation ||
            context.Token is not { Length: > 0 and <= 8192 } assertion ||
            ReadPinnedKeyId(assertion) is not { } keyId || validation.IssuerSigningKeyResolver is not { } resolve)
        {
            context.Reject(Errors.InvalidClient);
            return default;
        }

        context.ValidAudiences.Clear();
        context.ValidAudiences.Add(new Uri(new Uri(settings.Issuer), path).AbsoluteUri);
        validation.ValidAlgorithms = [SecurityAlgorithms.RsaSha256];
        validation.TryAllIssuerSigningKeys = false;
        validation.IssuerSigningKey = null;
        validation.IssuerSigningKeys = null;
        // OpenIddict's resolver provides the tenant client's registered signing keys,
        // but leaves key-ID matching to the caller when returning a candidate list.
        validation.IssuerSigningKeyResolver = (raw, token, headerKeyId, parameters) =>
            string.Equals(headerKeyId, keyId, StringComparison.Ordinal)
                ? resolve(raw, token, headerKeyId, parameters).Where(key => string.Equals(key.KeyId, keyId, StringComparison.Ordinal))
                : [];
        return default;
    }

    public async ValueTask HandleAsync(ProcessAuthenticationContext context)
    {
        if (context.ClientAssertionPrincipal is not { } principal)
        {
            return;
        }

        var now = clock.GetUtcNow();
        if (binding.TenantId is not { } tenantId || context.ClientId is not { Length: > 0 and <= 100 } clientId ||
            principal.FindAll(Claims.JwtId).ToArray() is not [var identifier] ||
            identifier.Value is not { Length: > 0 and <= 128 } assertionId ||
            principal.GetCreationDate() is not { } issuedAt || issuedAt < now - MaximumLifetime ||
            issuedAt > now + ClockTolerance || principal.GetExpirationDate() is not { } expiresAt ||
            expiresAt <= now || expiresAt <= issuedAt || expiresAt - issuedAt > MaximumLifetime ||
            !await replay.ReserveAsync(tenantId, clientId, assertionId, expiresAt - now + ClockTolerance, context.CancellationToken))
        {
            context.Reject(Errors.InvalidClient);
        }
    }

    private static string? ReadPinnedKeyId(string value)
    {
        try
        {
            var token = new JsonWebToken(value);
            return !token.IsEncrypted && token.Alg == SecurityAlgorithms.RsaSha256 && token.Kid is { Length: > 0 and <= 100 } &&
                !token.TryGetHeaderValue<JsonElement>("jwk", out _) && !token.TryGetHeaderValue<JsonElement>("jku", out _) &&
                !token.TryGetHeaderValue<JsonElement>("x5u", out _) && !token.TryGetHeaderValue<JsonElement>("crit", out _)
                ? token.Kid : null;
        }
        catch (Exception error) when (error is ArgumentException or SecurityTokenException)
        {
            return null;
        }
    }
}
