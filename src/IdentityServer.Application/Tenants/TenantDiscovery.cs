using System.Globalization;
using IdentityServer.Domain.Tenants;

namespace IdentityServer.Application.Tenants;

public sealed class TenantDiscovery(ITenantCatalog catalog)
{
    public async Task<TenantRecord?> ResolveAsync(
        string? tenantHint, string? email, string? organizationCode, CancellationToken cancellationToken)
    {
        if (tenantHint is not null && await FindActiveSlugAsync(tenantHint, cancellationToken) is { } hinted)
        {
            return hinted;
        }

        if (RequestDomain(email) is { } domain)
        {
            var matches = await catalog.FindActiveByDomainAsync(domain, cancellationToken);
            if (matches.Count == 1)
            {
                return matches[0];
            }
        }

        return organizationCode is null ? null : await FindActiveSlugAsync(organizationCode, cancellationToken);
    }

    public async Task<TenantRecord?> FindActiveSlugAsync(string slug, CancellationToken cancellationToken)
    {
        var canonical = slug.Trim().ToLowerInvariant();
        if (canonical.Length is 0 or > 63 || !canonical.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'))
        {
            return null;
        }

        var result = await catalog.FindBySlugAsync(canonical, cancellationToken);
        return result?.Status == TenantStatus.Active ? result : null;
    }

    private static string? RequestDomain(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || email.Length > 254)
        {
            return null;
        }

        var separator = email.LastIndexOf('@');
        if (separator <= 0 || separator == email.Length - 1)
        {
            return null;
        }

        try
        {
            return new IdnMapping().GetAscii(email[(separator + 1)..]).TrimEnd('.').ToLowerInvariant();
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
