using System.Security.Cryptography;
using System.Text.Json;
using IdentityServer.Application.ClientRegistry;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class ClientRegistry(
    TenantDbContext database,
    TenantBinding binding,
    IOpenIddictApplicationManager manager) : IClientRegistry
{
    private const string RequireDPoP = "identityserver.require_dpop";

    public async Task<ClientPolicy?> FindAsync(Guid tenantId, string clientId, CancellationToken cancellationToken)
    {
        if (binding.TenantId != tenantId ||
            await manager.FindByClientIdAsync(clientId, cancellationToken) is not TenantApplication app)
        {
            return null;
        }

        var permissions = await manager.GetPermissionsAsync(app, cancellationToken);
        var redirects = await manager.GetRedirectUrisAsync(app, cancellationToken);
        var logoutRedirects = await manager.GetPostLogoutRedirectUrisAsync(app, cancellationToken);
        var properties = await manager.GetPropertiesAsync(app, cancellationToken);
        return new ClientPolicy(app.Id, app.TenantId, clientId, app.DisplayName, app.FirstParty, redirects, logoutRedirects,
            Unprefix(permissions, Permissions.Prefixes.GrantType), Unprefix(permissions, Permissions.Prefixes.Scope),
            properties.TryGetValue(RequireDPoP, out var proof) && proof.ValueKind == JsonValueKind.True);
    }

    public async Task<IReadOnlyDictionary<string, string>> ReadScopeAudiencesAsync(
        Guid tenantId, string[] scopes, CancellationToken cancellationToken) =>
        await (from scope in database.Scopes.AsNoTracking()
               join resource in database.ApiResources.AsNoTracking()
                   on new { scope.TenantId, scope.ResourceId } equals new { resource.TenantId, resource.ResourceId }
               where scope.TenantId == tenantId && scopes.Contains(scope.Name!)
               select new { Scope = scope.Name!, Audience = resource.Name })
            .ToDictionaryAsync(row => row.Scope, row => row.Audience, StringComparer.Ordinal, cancellationToken);

    public Task<bool> RequiresScopeConsentAsync(Guid tenantId, string[] scopes, CancellationToken cancellationToken) =>
        database.Scopes.AsNoTracking().AnyAsync(scope => scope.TenantId == tenantId && scope.AlwaysRequireConsent &&
            scopes.Contains(scope.Name!), cancellationToken);

    public async Task<RegisteredConfidentialClient?> TryRegisterAsync(
        ConfidentialClientRegistration registration, CancellationToken cancellationToken)
    {
        if (binding.TenantId != registration.TenantId)
        {
            throw new InvalidOperationException("Client registration requires its resolved tenant route.");
        }

        if (await manager.FindByClientIdAsync(registration.ClientId, cancellationToken) is not null)
        {
            return null;
        }

        var app = new TenantApplication { Id = Guid.NewGuid(), TenantId = registration.TenantId };
        var descriptor = await BuildDescriptorAsync(registration, cancellationToken);
        var secret = descriptor.ClientType == ClientTypes.Public || registration.AssertionKey is not null ? null :
            Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await manager.PopulateAsync(app, descriptor, cancellationToken);
        try
        {
            await manager.CreateAsync(app, secret, cancellationToken);
            return new RegisteredConfidentialClient(app.Id, registration.ClientId, secret);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return null;
        }
        catch (OpenIddictExceptions.ValidationException)
        {
            if (await manager.FindByClientIdAsync(registration.ClientId, cancellationToken) is not null)
            {
                return null;
            }

            throw;
        }
    }

    public async Task<bool> TryReplaceAsync(ConfidentialClientRegistration registration, string expectedVersion,
        CancellationToken cancellationToken)
    {
        if (binding.TenantId != registration.TenantId ||
            await manager.FindByClientIdAsync(registration.ClientId, cancellationToken) is not TenantApplication app ||
            app.FirstParty || app.ConcurrencyToken != expectedVersion)
        {
            return false;
        }

        var changed = await BuildDescriptorAsync(registration, cancellationToken);
        if (changed.ClientType != app.ClientType || app.JsonWebKeySet is { Length: > 0 })
        {
            return false;
        }

        var descriptor = new OpenIddictApplicationDescriptor();
        await manager.PopulateAsync(descriptor, app, cancellationToken);
        descriptor.DisplayName = changed.DisplayName;
        descriptor.Permissions.Clear();
        descriptor.Permissions.UnionWith(changed.Permissions);
        descriptor.Requirements.Clear();
        descriptor.Requirements.UnionWith(changed.Requirements);
        descriptor.RedirectUris.Clear();
        descriptor.RedirectUris.UnionWith(changed.RedirectUris);
        descriptor.PostLogoutRedirectUris.Clear();
        descriptor.PostLogoutRedirectUris.UnionWith(changed.PostLogoutRedirectUris);
        descriptor.Properties.Remove(RequireDPoP);
        if (changed.Properties.TryGetValue(RequireDPoP, out var proof))
        {
            descriptor.Properties[RequireDPoP] = proof;
        }

        await manager.UpdateAsync(app, descriptor, cancellationToken);
        return true;
    }

    public async Task<bool> TryRemoveAsync(Guid tenantId, string clientId, string expectedVersion,
        CancellationToken cancellationToken)
    {
        if (binding.TenantId != tenantId ||
            await manager.FindByClientIdAsync(clientId, cancellationToken) is not TenantApplication app ||
            app.FirstParty || app.ConcurrencyToken != expectedVersion)
        {
            return false;
        }

        await manager.DeleteAsync(app, cancellationToken);
        return true;
    }

    private async Task<OpenIddictApplicationDescriptor> BuildDescriptorAsync(ConfidentialClientRegistration registration,
        CancellationToken cancellationToken)
    {
        var publicClient = registration.Profile is "spa" or "mobile" or "device";
        var service = registration.Profile == "service";
        var device = registration.Profile == "device";
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = registration.ClientId, DisplayName = registration.DisplayName,
            ClientType = publicClient ? ClientTypes.Public : ClientTypes.Confidential, ConsentType = ConsentTypes.Explicit,
            Permissions =
            {
                Permissions.Endpoints.Token, Permissions.Endpoints.Revocation,
                Permissions.Prefixes.GrantType + registration.Grant,
            },
        };
        if (device)
        {
            descriptor.Permissions.Add(Permissions.Endpoints.DeviceAuthorization);
        }
        else if (!service)
        {
            descriptor.Permissions.Add(Permissions.Endpoints.Authorization);
            if (registration.AllowPushedAuthorization)
            {
                descriptor.Permissions.Add(Permissions.Endpoints.PushedAuthorization);
            }
            descriptor.Permissions.Add(Permissions.ResponseTypes.Code);
            descriptor.Requirements.Add(Requirements.Features.ProofKeyForCodeExchange);
            if (registration.Scopes.Contains(Scopes.OfflineAccess, StringComparer.Ordinal))
            {
                descriptor.Permissions.Add(Permissions.GrantTypes.RefreshToken);
            }
        }
        else
        {
            descriptor.Permissions.Add(Permissions.Endpoints.Introspection);
            if (registration.AllowTokenExchange)
            {
                descriptor.Permissions.Add(Permissions.Prefixes.GrantType + GrantTypes.TokenExchange);
                var exchangeTargets = await ReadScopeAudiencesAsync(registration.TenantId, registration.Scopes.ToArray(),
                    cancellationToken);
                foreach (var audience in exchangeTargets.Values.Distinct(StringComparer.Ordinal))
                {
                    descriptor.Permissions.Add(Permissions.Prefixes.Audience + audience);
                    if (Uri.TryCreate(audience, UriKind.Absolute, out _))
                    {
                        descriptor.Permissions.Add(Permissions.Prefixes.Resource + audience);
                    }
                }
            }
        }

        descriptor.Permissions.UnionWith(registration.Scopes.Select(scope => Permissions.Prefixes.Scope + scope));
        descriptor.RedirectUris.UnionWith(registration.RedirectUris);
        descriptor.PostLogoutRedirectUris.UnionWith(registration.PostLogoutRedirectUris);
        if (registration.RequireDPoP)
        {
            descriptor.Properties[RequireDPoP] = JsonSerializer.SerializeToElement(true);
        }

        if (registration.AssertionKey is { } assertion)
        {
            descriptor.JsonWebKeySet = new JsonWebKeySet();
            descriptor.JsonWebKeySet.Keys.Add(new JsonWebKey
            {
                Kid = assertion.KeyId, Kty = "RSA", Use = "sig", Alg = SecurityAlgorithms.RsaSha256,
                N = assertion.Modulus, E = assertion.Exponent,
            });
        }

        return descriptor;
    }

    private static string[] Unprefix(IEnumerable<string> permissions, string prefix) =>
        permissions.Where(permission => permission.StartsWith(prefix, StringComparison.Ordinal))
            .Select(permission => permission[prefix.Length..]).ToArray();
}
