using System.Security.Cryptography;
using IdentityServer.Application.ClientRegistry;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class ClientRegistry(
    TenantDbContext database,
    TenantBinding binding,
    IOpenIddictApplicationManager manager) : IClientRegistry
{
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
        return new ClientPolicy(app.Id, app.TenantId, clientId, app.DisplayName, app.FirstParty, redirects, logoutRedirects,
            Unprefix(permissions, Permissions.Prefixes.GrantType), Unprefix(permissions, Permissions.Prefixes.Scope));
    }

    public async Task<IReadOnlyDictionary<string, string>> ReadScopeAudiencesAsync(
        Guid tenantId, string[] scopes, CancellationToken cancellationToken) =>
        await (from scope in database.Scopes.AsNoTracking()
               join resource in database.ApiResources.AsNoTracking()
                   on new { scope.TenantId, scope.ResourceId } equals new { resource.TenantId, resource.ResourceId }
               where scope.TenantId == tenantId && scopes.Contains(scope.Name!)
               select new { Scope = scope.Name!, Audience = resource.Name })
            .ToDictionaryAsync(row => row.Scope, row => row.Audience, StringComparer.Ordinal, cancellationToken);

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
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = registration.ClientId, DisplayName = registration.DisplayName,
            ClientType = ClientTypes.Confidential, ConsentType = ConsentTypes.Explicit,
            Permissions =
            {
                Permissions.Endpoints.Authorization, Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode, Permissions.ResponseTypes.Code,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };
        descriptor.Permissions.UnionWith(registration.Scopes.Select(scope => Permissions.Prefixes.Scope + scope));
        descriptor.RedirectUris.UnionWith(registration.RedirectUris);
        descriptor.PostLogoutRedirectUris.UnionWith(registration.PostLogoutRedirectUris);

        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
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

    private static string[] Unprefix(IEnumerable<string> permissions, string prefix) =>
        permissions.Where(permission => permission.StartsWith(prefix, StringComparison.Ordinal))
            .Select(permission => permission[prefix.Length..]).ToArray();
}
