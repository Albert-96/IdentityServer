using System.Security.Claims;
using System.Text.Json;
using IdentityServer.Application.Authorization;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.Audit;
using IdentityServer.Domain.Identity;
using IdentityServer.Host.U1;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U4;

internal sealed class EmployeeSupportExchange(IssuerSettings settings, TimeProvider clock, IServiceScopeFactory scopes)
{
    internal static readonly object PendingSupport = new();

    public static bool IsRequested(OpenIddictRequest request, IssuerSettings settings) =>
        request.HasParameter("target_tenant_id") || request.GetScopes().Contains(settings.EmployeeSupportScope, StringComparer.Ordinal) ||
        request.GetAudiences().Concat(request.GetResources()).Contains(settings.InternalTenantOperationsAudience, StringComparer.Ordinal);

    public static bool HasExpectedRequest(OpenIddictRequest request, IssuerSettings settings) =>
        settings.ProductTenantId is { } product && product != Guid.Empty &&
        !string.IsNullOrWhiteSpace(settings.EmployeePortalClientId) && request.ClientId == settings.EmployeePortalClientId &&
        request.GetAudiences().Concat(request.GetResources()).Distinct(StringComparer.Ordinal).ToArray() is [var target] &&
        target == settings.InternalTenantOperationsAudience && request.GetScopes().ToArray() is [var scope] &&
        scope == settings.EmployeeSupportScope && request.SubjectTokenType == TokenTypeIdentifiers.AccessToken &&
        request.RequestedTokenType is null or TokenTypeIdentifiers.AccessToken && request.ActorToken is null;

    public async Task<IResult?> PrepareAsync(HttpContext http, OpenIddictRequest request)
    {
        var services = http.RequestServices;
        var cancellationToken = http.RequestAborted;
        if (!HasExpectedRequest(request, settings) || settings.ProductTenantId is not { } product ||
            services.GetRequiredService<TenantBinding>().TenantId != product ||
            string.IsNullOrWhiteSpace(settings.EmployeePortalAudience) ||
            !Guid.TryParseExact((string?)request.GetParameter("target_tenant_id"), "D", out var target) || target == Guid.Empty ||
            http.Items[TokenExchangeRouting.SubjectItem] is not ClaimsPrincipal source ||
            source.Identity?.IsAuthenticated != true || source.GetClaim("subject_kind") != "user" ||
            source.HasClaim(claim => claim.Type == "act") ||
            !ResourceTokenAuthorization.TryReadProofBinding(source, out var boundProof) || boundProof is not null ||
            !Guid.TryParse(source.GetClaim(IssuerClaims.Tenant), out var issuingTenant) || issuingTenant != product ||
            !Guid.TryParse(source.GetClaim(Claims.Subject), out var actor) || actor == Guid.Empty ||
            !source.GetAudiences().Contains(settings.EmployeePortalAudience, StringComparer.Ordinal))
        {
            return null;
        }

        var database = services.GetRequiredService<TenantDbContext>();
        if (!await database.Applications.AsNoTracking().AnyAsync(application => application.TenantId == product &&
            application.ClientId == settings.EmployeePortalClientId && application.FirstParty &&
            application.ClientType == ClientTypes.Confidential, cancellationToken))
        {
            return null;
        }

        var roles = await (from grant in database.AdminRoleGrants.AsNoTracking()
                           join user in database.Users.AsNoTracking()
                           on new { TenantId = grant.TenantScope, UserId = grant.PrincipalId } equals new { user.TenantId, user.UserId }
                           where grant.TenantScope == product && grant.PrincipalId == actor &&
                               user.AccountKind == AccountKind.Human && user.Status == UserStatus.Active
                           select grant.Role).ToListAsync(cancellationToken);
        if (!PlatformRoles.CanManageTenants(roles))
        {
            await SaveAsync(services.GetRequiredService<CatalogDbContext>(), new SupportApproval(Guid.NewGuid(), actor, target,
                clock.GetUtcNow(), BrowserResponses.TraceId()), allowed: false, cancellationToken);
            return null;
        }

        var targetScope = scopes.CreateAsyncScope();
        http.Response.RegisterForDisposeAsync(targetScope);
        var targetServices = targetScope.ServiceProvider;
        if (await targetServices.GetRequiredService<TenantRoute>().BindActiveAsync(target, cancellationToken) is null ||
            await targetServices.GetRequiredService<TenantDbContext>().Users.AsNoTracking().SingleOrDefaultAsync(user =>
                user.TenantId == target && user.AccountKind == AccountKind.PlatformSupport &&
                user.Status == UserStatus.Active && user.CredentialReference == null, cancellationToken) is not { } support)
        {
            await SaveAsync(services.GetRequiredService<CatalogDbContext>(), new SupportApproval(Guid.NewGuid(), actor, target,
                clock.GetUtcNow(), BrowserResponses.TraceId()), allowed: false, cancellationToken);
            return null;
        }

        var approval = new SupportApproval(Guid.NewGuid(), actor, target, clock.GetUtcNow(), BrowserResponses.TraceId());
        http.Items[PendingSupport] = approval;
        var identity = new ClaimsIdentity("EmployeeSupport");
        identity.AddClaim(new Claim(Claims.Subject, support.UserId.ToString("D")).SetDestinations(Destinations.AccessToken));
        identity.AddClaim(new Claim(IssuerClaims.Tenant, target.ToString("D")).SetDestinations(Destinations.AccessToken));
        identity.AddClaim(new Claim("subject_kind", "support").SetDestinations(Destinations.AccessToken));
        identity.AddClaim(new Claim("act", JsonSerializer.Serialize(new { sub = actor.ToString("D") }), JsonClaimValueTypes.Json)
            .SetDestinations(Destinations.AccessToken));
        var principal = new ClaimsPrincipal(identity);
        principal.SetScopes(settings.EmployeeSupportScope);
        principal.SetResources(settings.InternalTenantOperationsAudience);
        principal.SetAccessTokenLifetime(TimeSpan.FromMinutes(10));
        return Results.SignIn(principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    internal static async Task SaveAsync(CatalogDbContext catalog, SupportApproval approval, bool allowed,
        CancellationToken cancellationToken)
    {
        var outcome = allowed ? AuditOutcome.Succeeded : AuditOutcome.Denied;
        catalog.EmployeeSupportRequests.Add(new(approval.RequestId, approval.Actor, approval.Target, approval.Timestamp,
            allowed ? "issued" : "denied", allowed ? approval.Timestamp.AddMinutes(10) : null));
        var audit = new AuditEvent(approval.RequestId, AuditScope.Tenant, AuditEventType.PlatformAdministration, outcome,
            approval.Timestamp, approval.Trace, approval.Target, approval.Actor, approval.RequestId, null, null,
            AuditAction.Create, AuditObjectType.SupportRequest);
        catalog.AdministrativeAudit.Add(new()
        {
            EventId = approval.RequestId,
            TenantId = approval.Target,
            SafePayload = JsonSerializer.Serialize(audit),
            CreatedAt = approval.Timestamp,
        });
        await catalog.SaveChangesAsync(cancellationToken);
    }

    internal sealed record SupportApproval(Guid RequestId, Guid Actor, Guid Target, DateTimeOffset Timestamp, string Trace);
}

internal sealed class EmployeeSupportTokenResponse(IHttpContextAccessor accessor, IServiceProvider services)
    : IOpenIddictServerHandler<GenerateTokenContext>, IOpenIddictServerHandler<ApplyTokenResponseContext>
{
    public ValueTask HandleAsync(GenerateTokenContext context)
    {
        if (context.TokenType == TokenTypeIdentifiers.AccessToken &&
            accessor.HttpContext?.Items.ContainsKey(EmployeeSupportExchange.PendingSupport) == true)
        {
            // C08 tokens are intentionally short-lived and do not use tenant token storage.
            context.CreateTokenEntry = false;
            context.IsReferenceToken = false;
        }

        return ValueTask.CompletedTask;
    }

    public async ValueTask HandleAsync(ApplyTokenResponseContext context)
    {
        if (context.Response.AccessToken is not null &&
            accessor.HttpContext?.Items[EmployeeSupportExchange.PendingSupport] is EmployeeSupportExchange.SupportApproval approval)
        {
            await EmployeeSupportExchange.SaveAsync(services.GetRequiredService<CatalogDbContext>(), approval, allowed: true,
                context.CancellationToken);
        }
    }
}
