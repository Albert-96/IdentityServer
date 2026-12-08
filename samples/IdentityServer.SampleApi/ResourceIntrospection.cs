using System.Security.Claims;
using System.Text.Json;

namespace IdentityServer.SampleApi;

internal sealed record ResourceIntrospectionSettings(Uri Issuer, string ClientId, string ClientSecret, string TenantHint);

internal sealed class ResourceIntrospection(HttpClient client, ResourceIntrospectionSettings settings)
{
    public async Task<ClaimsPrincipal?> AuthenticateAsync(string token, CancellationToken cancellationToken)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["token"] = token,
            ["client_id"] = settings.ClientId,
            ["client_secret"] = settings.ClientSecret,
            ["tenant_hint"] = settings.TenantHint,
        });

        try
        {
            using var response = await client.PostAsync(new Uri(settings.Issuer, "/connect/introspect"), form, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var json = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
            var result = json.RootElement;
            if (result.ValueKind != JsonValueKind.Object ||
                !result.TryGetProperty("active", out var active) || active.ValueKind != JsonValueKind.True ||
                !result.TryGetProperty("token_usage", out var tokenType) || tokenType.ValueKind != JsonValueKind.String ||
                tokenType.GetString() != "access_token" ||
                (result.TryGetProperty("iss", out var issuer) &&
                (issuer.ValueKind != JsonValueKind.String || issuer.GetString() != settings.Issuer.AbsoluteUri)))
            {
                return null;
            }

            var identity = new ClaimsIdentity("Introspection");
            foreach (var key in new[] { "tenant_id", "sub", "scope", "subject_kind" })
            {
                if (result.TryGetProperty(key, out var claim) && claim.ValueKind == JsonValueKind.String)
                {
                    identity.AddClaim(new Claim(key, claim.GetString()!));
                }
            }

            if (result.TryGetProperty("aud", out var audience))
            {
                if (audience.ValueKind == JsonValueKind.String)
                {
                    identity.AddClaim(new Claim("aud", audience.GetString()!));
                }
                else if (audience.ValueKind == JsonValueKind.Array)
                {
                    foreach (var value in audience.EnumerateArray())
                    {
                        if (value.ValueKind != JsonValueKind.String)
                        {
                            return null;
                        }

                        identity.AddClaim(new Claim("aud", value.GetString()!));
                    }
                }
            }

            if (result.TryGetProperty("cnf", out var confirmation))
            {
                if (confirmation.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                identity.AddClaim(new Claim("cnf", confirmation.GetRawText()));
            }

            return new ClaimsPrincipal(identity);
        }
        catch (Exception error) when (error is HttpRequestException or JsonException or IOException ||
            error is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return null;
        }
    }
}
