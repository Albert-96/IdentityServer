using System.Security.Claims;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Host.U1;

internal sealed class UserIdentityClaimPolicy(TenantDbContext database)
{
    public async Task<(string? Email, string? PreferredUsername)> ReadAsync(TenantUser user, string[] scopes,
        CancellationToken cancellationToken)
    {
        var email = scopes.Contains(Scopes.Email, StringComparer.Ordinal);
        var profile = scopes.Contains(Scopes.Profile, StringComparer.Ordinal);
        if (!email && !profile)
        {
            return default;
        }

        var mappings = await database.Scopes.AsNoTracking()
            .Where(scope => scope.TenantId == user.TenantId && scopes.Contains(scope.Name!))
            .Select(scope => new { scope.ResourceId, scope.Claims }).ToListAsync(cancellationToken);
        if (mappings.Count == 0)
        {
            return default;
        }

        // A multi-audience access token is readable by every selected resource.
        // Release a claim only when each selected resource authorizes it.
        var perResource = mappings.GroupBy(mapping => mapping.ResourceId)
            .Select(resource => resource.SelectMany(mapping => mapping.Claims).ToHashSet(StringComparer.Ordinal)).ToArray();
        return (email && perResource.All(resource => resource.Contains(Claims.Email)) ? user.Email : null,
            profile && perResource.All(resource => resource.Contains(Claims.PreferredUsername)) ? user.UserName : null);
    }

    public async Task ApplyAsync(ClaimsPrincipal principal, Guid tenantId, Guid subjectId, long credentialVersion,
        IEnumerable<string> scopes, CancellationToken cancellationToken)
    {
        var selected = scopes.ToArray();
        principal.SetClaim(Claims.Email, (string?)null).SetClaim(Claims.PreferredUsername, (string?)null);
        if (principal.Identity is not ClaimsIdentity identity ||
            !selected.Contains(Scopes.Email, StringComparer.Ordinal) && !selected.Contains(Scopes.Profile, StringComparer.Ordinal))
        {
            return;
        }

        var user = await database.Users.AsNoTracking().SingleOrDefaultAsync(account => account.TenantId == tenantId &&
            account.UserId == subjectId && account.Status == UserStatus.Active && account.AccountKind == AccountKind.Human &&
            account.CredentialVersion == credentialVersion, cancellationToken);
        if (user is null)
        {
            return;
        }

        var claims = await ReadAsync(user, selected, cancellationToken);
        AddIfAllowed(Claims.Email, claims.Email);
        AddIfAllowed(Claims.PreferredUsername, claims.PreferredUsername);

        void AddIfAllowed(string name, string? value)
        {
            if (value is not null)
            {
                identity.AddClaim(new Claim(name, value).SetDestinations(Destinations.AccessToken, Destinations.IdentityToken));
            }
        }
    }
}
