using System.Text.Json;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal sealed class ResourceEncryptedAccessToken(IHttpContextAccessor accessor, IServiceProvider services)
    : IOpenIddictServerHandler<GenerateTokenContext>, IOpenIddictServerHandler<ValidateTokenContext>
{
    internal static readonly object CredentialsItem = new();
    private const string ResourceEncrypted = "identityserver.resource_encrypted";

    public async ValueTask HandleAsync(GenerateTokenContext context)
    {
        if (context.TokenType != TokenTypeIdentifiers.AccessToken ||
            accessor.HttpContext?.Items[CredentialsItem] is not EncryptingCredentials target)
        {
            return;
        }

        var tokens = services.GetRequiredService<IOpenIddictTokenManager>();
        if (context.Token is not { Length: > 0 } internalToken || context.Principal.GetTokenId() is not { Length: > 0 } identifier ||
            await tokens.FindByIdAsync(identifier, context.CancellationToken) is not { } entry)
        {
            throw new InvalidOperationException("Resource encrypted access tokens require an issuer-protected validation record.");
        }

        // The issuer and resource deliberately use different encryption keys.
        // Store the issuer-only ciphertext and hash the on-the-wire resource token
        // through OpenIddict's normal reference identifier update.
        var security = context.SecurityTokenDescriptor;
        var issuerEncryption = security.EncryptingCredentials
            ?? throw new InvalidOperationException("The issuer validation copy must be encrypted.");
        string resourceToken;
        try
        {
            security.EncryptingCredentials = target;
            resourceToken = context.SecurityTokenHandler.CreateToken(security);
        }
        finally
        {
            security.EncryptingCredentials = issuerEncryption;
        }

        var descriptor = new OpenIddictTokenDescriptor();
        await tokens.PopulateAsync(descriptor, entry, context.CancellationToken);
        descriptor.Payload = internalToken;
        descriptor.Principal = context.Principal;
        descriptor.ReferenceId = resourceToken;
        descriptor.Properties[ResourceEncrypted] = JsonSerializer.SerializeToElement(true);
        await tokens.UpdateAsync(entry, descriptor, context.CancellationToken);
        context.Token = resourceToken;
    }

    public async ValueTask HandleAsync(ValidateTokenContext context)
    {
        if (context.Token is not { Length: > 0 and <= 16384 } token || token.Count(character => character == '.') != 4 ||
            context.ValidTokenTypes.Count != 0 && !context.ValidTokenTypes.Contains(TokenTypeIdentifiers.AccessToken))
        {
            return;
        }

        var tokens = services.GetRequiredService<IOpenIddictTokenManager>();
        if (await tokens.FindByReferenceIdAsync(token, context.CancellationToken) is not { } entry)
        {
            // Older issuer-encrypted access tokens and other native JWTs are
            // still handled by OpenIddict's standard validation.
            return;
        }

        var properties = await tokens.GetPropertiesAsync(entry, context.CancellationToken);
        if (!properties.TryGetValue(ResourceEncrypted, out var marker) || marker.ValueKind != JsonValueKind.True ||
            !await tokens.HasTypeAsync(entry, TokenTypeIdentifiers.AccessToken, context.CancellationToken) ||
            await tokens.GetPayloadAsync(entry, context.CancellationToken) is not { Length: > 0 } payload)
        {
            context.Reject(Errors.InvalidToken);
            return;
        }

        context.IsReferenceToken = true;
        context.Token = payload;
        context.TokenId = await tokens.GetIdAsync(entry, context.CancellationToken);
    }
}
