using System.Security.Claims;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Host.U2;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.WebUtilities;

namespace IdentityServer.Host.U1;

[ApiController]
[Route("connect")]
public sealed class ProtocolController : ControllerBase
{
    [HttpGet("authorize")]
    public async Task<IResult> AuthorizeAsync(
        [FromServices] ISharedAuthorizationState state,
        [FromServices] TimeProvider clock,
        [FromServices] BrowserAuthorization authorization,
        [FromServices] IClientRegistry clients)
    {
        var context = HttpContext;
        if (context.Items[PushedAuthorizationRouting.BrowserReference] is string reference &&
            context.GetOpenIddictServerRequest() is { } pushed)
        {
            await BrowserFlowMiddleware.BeginPushedAsync(context, pushed, state, clock, reference);
            return Results.Empty;
        }

        if (context.Items[BrowserFlowMiddleware.RequestItem] is not BrowserAuthorizationRequest request ||
            request.TenantId is not { } tenantId || request.UserId is not { } user || request.SessionId is not { } sessionId ||
            await state.GetSessionAsync(tenantId, sessionId) is not { } session ||
            !await AllowsAuthorizationAsync(context, request, session) ||
            request.MaximumAge is { } allowedAge && allowedAge > TimeSpan.Zero &&
                !context.RequestServices.GetRequiredService<AccountSessions>().Satisfies(session, request.RequestedAssurance, allowedAge) ||
            await authorization.MatchClientAsync(tenantId, request, context.RequestAborted) is not { } client ||
            client.ApplicationId != request.ApplicationId)
        {
            return Reject(Errors.AccessDenied);
        }

        if (!await ConsentActiveAsync(context, request, session, client))
        {
            return Reject(Errors.AccessDenied);
        }

        var requestedScopes = ResourceScopes(request.Scopes);
        var audiences = await clients.ReadScopeAudiencesAsync(tenantId, requestedScopes, context.RequestAborted);
        var resources = audiences.Values.Distinct(StringComparer.Ordinal).ToArray();
        if (requestedScopes.Any(scope => !audiences.ContainsKey(scope)) ||
            !await AccessTokenFormat.SetAsync(context, tenantId, resources))
        {
            return Reject(Errors.InvalidScope);
        }

        var proofKey = request.DPoPKeyThumbprint;
        if ((client.RequireDPoP || AccessTokenFormat.RequiresProof(context) || proofKey is not null) &&
            !ValidProofKey(proofKey))
        {
            return Reject(Errors.InvalidRequest);
        }

        if (request.Expiry <= clock.GetUtcNow() ||
            !await state.ReplaceRequestAsync(request, request with { Status = BrowserRequestStatus.CodeIssued }))
        {
            return Reject(Errors.AccessDenied);
        }

        var identity = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        identity.AddClaim(new Claim(Claims.Subject, user.ToString()));
        identity.AddClaim(new Claim(IssuerClaims.Tenant, tenantId.ToString()));
        identity.AddClaim(new Claim(IssuerClaims.Session, request.SessionId!.Value.ToString()));
        identity.AddClaim(new Claim(IssuerClaims.Flow, request.RequestId.ToString()));
        identity.AddClaim(new Claim("subject_kind", "user"));
        if (proofKey is not null)
        {
            identity.AddClaim(new Claim("issuer_dpop_jkt", proofKey));
        }
        if (session.AuthenticatedAt is { } authenticatedAt)
        {
            identity.AddClaim(new Claim(Claims.AuthenticationTime, authenticatedAt.ToUnixTimeSeconds()
                .ToString(System.Globalization.CultureInfo.InvariantCulture), ClaimValueTypes.Integer64));
        }

        var principal = new ClaimsPrincipal(identity)
            .SetScopes(request.Scopes)
            .SetResources(resources)
            .SetDestinations(claim => claim.Type switch
            {
                IssuerClaims.Tenant => [Destinations.AccessToken, Destinations.IdentityToken],
                "subject_kind" => [Destinations.AccessToken],
                IssuerClaims.Session or Claims.AuthenticationTime => [Destinations.IdentityToken],
                _ => [],
            });
        if (!AccountBrowserSignIn.IsExempt(request, client, context.RequestServices.GetRequiredService<IssuerSettings>()))
        {
            principal.SetAuthorizationId(request.RequestId.ToString());
        }

        context.RequestServices.GetRequiredService<TenantSessionBinding>().Bind(session);

        return new TransactionalUserSignIn(principal, () => ConsentActiveAsync(context, request, session, client));
    }

    [HttpPost("token")]
    public async Task<IResult> ExchangeAsync(
        [FromServices] ISharedAuthorizationState state,
        [FromServices] TimeProvider clock,
        [FromServices] BrowserAuthorization authorization,
        [FromServices] IClientRegistry clients)
    {
        var context = HttpContext;
        var exchange = context.GetOpenIddictServerRequest();
        if (exchange is not null && exchange.IsClientCredentialsGrantType())
        {
            return await IssueServiceTokenAsync(context, exchange, clients);
        }

        if (exchange is not null && exchange.IsTokenExchangeGrantType())
        {
            if (IdentityServer.Host.U4.EmployeeSupportExchange.IsRequested(exchange,
                    context.RequestServices.GetRequiredService<IssuerSettings>()))
            {
                return await context.RequestServices.GetRequiredService<IdentityServer.Host.U4.EmployeeSupportExchange>()
                    .PrepareAsync(context, exchange) ?? Reject(Errors.InvalidGrant);
            }

            return await ExchangeServiceTokenAsync(context, exchange, clients);
        }

        var codeAuthentication = await context.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        var principal = codeAuthentication.Principal;
        if (exchange is not null && exchange.IsDeviceCodeGrantType())
        {
            return principal is null ? Reject(Errors.InvalidGrant) : await ExchangeDeviceAsync(context, exchange, principal, state);
        }

        if (exchange is not null && exchange.IsRefreshTokenGrantType())
        {
            return principal is null ? Reject(Errors.InvalidGrant) : await RefreshAsync(context, exchange, principal, clients, state);
        }

        if (exchange is null || principal is null || !exchange.IsAuthorizationCodeGrantType() ||
            !IssuerClaims.TryReadSession(principal, out var tenantId, out var user, out var sessionId) ||
            !Guid.TryParse(principal.GetClaim(IssuerClaims.Flow), out var flow) ||
            await state.GetRequestAsync(flow) is not { Status: BrowserRequestStatus.CodeIssued } request ||
            await state.GetSessionAsync(tenantId, sessionId) is not { } session ||
            !BrowserAuthorization.IsBoundToSession(request, session, clock.GetUtcNow()) ||
            !string.Equals(request.ClientId, exchange.ClientId, StringComparison.Ordinal) ||
            !await AllowsAuthorizationAsync(context, request, session))
        {
            return Reject(Errors.InvalidGrant);
        }

        if (await authorization.MatchClientAsync(tenantId, request, context.RequestAborted) is not { } client ||
            request.ApplicationId != client.ApplicationId || !await ConsentActiveAsync(context, request, session, client))
        {
            return Reject(Errors.InvalidGrant);
        }

        var requestedScopes = ResourceScopes(request.Scopes);
        var audiences = await clients.ReadScopeAudiencesAsync(tenantId, requestedScopes, context.RequestAborted);
        if (requestedScopes.Any(scope => !audiences.ContainsKey(scope)))
        {
            return Reject(Errors.InvalidGrant);
        }

        context.RequestServices.GetRequiredService<TenantSessionBinding>().Bind(session);
        var resources = audiences.Values.Distinct(StringComparer.Ordinal).ToArray();
        if (!await AccessTokenFormat.SetAsync(context, tenantId, resources))
        {
            return Reject(Errors.InvalidScope);
        }

        principal.SetResources(resources);
        await context.RequestServices.GetRequiredService<UserIdentityClaimPolicy>().ApplyAsync(
            principal, tenantId, user, session.CredentialVersion, request.Scopes, context.RequestAborted);
        if (!await BindProofAsync(context, principal, client.RequireDPoP, principal.GetClaim("issuer_dpop_jkt"),
            requireExistingBinding: true))
        {
            return Reject("invalid_dpop_proof");
        }

        return new TransactionalUserSignIn(principal, () => ConsentActiveAsync(context, request, session, client));
    }

    private static async Task<IResult> ExchangeDeviceAsync(HttpContext context, OpenIddictRequest request,
        ClaimsPrincipal principal, ISharedAuthorizationState shared)
    {
        var services = context.RequestServices;
        if (context.Items[DeviceProtocolRouting.ApprovedPollItem] is not DeviceAuthorizationTransaction
            { TenantId: var tenantId, TransactionId: var transactionId, UserId: { } userId, SessionId: { } sessionId } approval ||
            !Guid.TryParse(principal.GetClaim(Claims.Subject), out var authenticatedSubject) || authenticatedSubject != userId ||
            services.GetRequiredService<TenantBinding>().TenantId != tenantId ||
            request.ClientId is not { } clientId ||
            await services.GetRequiredService<IClientRegistry>().FindAsync(tenantId, clientId, context.RequestAborted) is not { } client ||
            !client.Grants.Contains(GrantTypes.DeviceCode, StringComparer.Ordinal) ||
            ResourceScopes(approval.Scope).Any(scope => !client.Scopes.Contains(scope, StringComparer.Ordinal)) ||
            await shared.GetSessionAsync(tenantId, sessionId) is not { } session || session.UserId != userId ||
            !await services.GetRequiredService<AccountSessions>().IsCurrentAsync(session, context.RequestAborted) ||
            !await services.GetRequiredService<IAccountAuthorizationStore>().IsGrantActiveAsync(
                new(new(tenantId, userId), client.ApplicationId, DeviceProtocolRouting.GrantId(transactionId), approval.Scope,
                    session.CredentialVersion), context.RequestAborted))
        {
            return Reject(Errors.InvalidGrant);
        }

        var resources = approval.Audience is { } audience ? new[] { audience } : [];
        if (!await AccessTokenFormat.SetAsync(context, tenantId, resources))
        {
            return Reject(Errors.InvalidScope);
        }

        services.GetRequiredService<TenantSessionBinding>().Bind(session);
        if (!await BindProofAsync(context, principal, client.RequireDPoP, approval.ProofBinding, requireExistingBinding: true))
        {
            return Reject("invalid_dpop_proof");
        }

        principal.SetAuthorizationId(DeviceProtocolRouting.GrantId(transactionId).ToString())
            .SetClaim(IssuerClaims.Session, sessionId.ToString())
            .SetClaim(IssuerClaims.Tenant, tenantId.ToString())
            .SetClaim("subject_kind", "user")
            .SetScopes(approval.Scope)
            .SetResources(resources)
            .SetDestinations(claim => claim.Type switch
            {
                IssuerClaims.Tenant => [Destinations.AccessToken, Destinations.IdentityToken],
                "subject_kind" => [Destinations.AccessToken],
                IssuerClaims.Session => [Destinations.IdentityToken],
                _ => [],
            });
        await services.GetRequiredService<UserIdentityClaimPolicy>().ApplyAsync(principal, tenantId, userId,
            session.CredentialVersion, approval.Scope, context.RequestAborted);
        return new TransactionalUserSignIn(principal, async () =>
        {
            return await services.GetRequiredService<DeviceAuthorizationStore>().TryConsumeAsync(
                tenantId, transactionId, clientId, userId, sessionId, context.RequestAborted) &&
                await services.GetRequiredService<IAccountAuthorizationStore>().IsGrantActiveAsync(
                    new(new(tenantId, userId), client.ApplicationId, DeviceProtocolRouting.GrantId(transactionId),
                        approval.Scope, session.CredentialVersion), context.RequestAborted);
        });
    }

    private static async Task<IResult> RefreshAsync(HttpContext context, OpenIddictRequest request,
        ClaimsPrincipal principal, IClientRegistry clients, ISharedAuthorizationState shared)
    {
        var services = context.RequestServices;
        var cancellationToken = context.RequestAborted;
        if (!IssuerClaims.TryReadSession(principal, out var tenantId, out var userId, out var sessionId) ||
            services.GetRequiredService<TenantBinding>().TenantId != tenantId ||
            !Guid.TryParse(principal.GetAuthorizationId(), out var grantId) ||
            !Guid.TryParse(principal.GetTokenId(), out var tokenId) ||
            request.ClientId is not { Length: > 0 } clientId ||
            await clients.FindAsync(tenantId, clientId, cancellationToken) is not { } client ||
            !client.Grants.Contains(GrantTypes.RefreshToken, StringComparer.Ordinal) ||
            await shared.GetSessionAsync(tenantId, sessionId) is not { } session || session.UserId != userId ||
            !RefreshTokenExpiration.PreserveFamily(principal, services.GetRequiredService<TimeProvider>().GetUtcNow()))
        {
            return Reject(Errors.InvalidGrant);
        }

        var database = services.GetRequiredService<TenantDbContext>();
        if (await database.Tokens.AsNoTracking().SingleOrDefaultAsync(entry =>
                entry.Id == tokenId && entry.TenantId == tenantId && entry.SessionId == sessionId,
                cancellationToken) is not { Status: Statuses.Valid, CredentialVersion: { } version } ||
            !await services.GetRequiredService<AccountSessions>().IsRefreshAllowedAsync(
                new(tenantId, userId), grantId, sessionId, version, cancellationToken))
        {
            return Reject(Errors.InvalidGrant);
        }

        var grantedScopes = principal.GetScopes();
        var scopes = request.GetScopes();
        if (scopes.IsDefaultOrEmpty)
        {
            scopes = grantedScopes;
        }

        if (scopes.Any(scope => !grantedScopes.Contains(scope, StringComparer.Ordinal) ||
            (scope is not (Scopes.OpenId or Scopes.OfflineAccess) &&
            !client.Scopes.Contains(scope, StringComparer.Ordinal))))
        {
            return Reject(Errors.InvalidScope);
        }

        var resourceScopes = ResourceScopes(scopes);
        var audiences = await clients.ReadScopeAudiencesAsync(tenantId, resourceScopes, cancellationToken);
        var resources = audiences.Values.Distinct(StringComparer.Ordinal).ToArray();
        if (resourceScopes.Length != audiences.Count || !await AccessTokenFormat.SetAsync(context, tenantId, resources))
        {
            return Reject(Errors.InvalidScope);
        }

        principal.SetScopes(scopes).SetResources(resources);
        await services.GetRequiredService<UserIdentityClaimPolicy>().ApplyAsync(principal, tenantId, userId,
            session.CredentialVersion, scopes, cancellationToken);
        if (!await BindProofAsync(context, principal, client.RequireDPoP, principal.GetClaim("issuer_dpop_jkt"),
            requireExistingBinding: true))
        {
            return Reject("invalid_dpop_proof");
        }

        services.GetRequiredService<TenantSessionBinding>().Bind(session);
        return new TransactionalUserSignIn(principal, async () =>
        {
            // Redeem in one conditional write before creating the replacement, on
            // the same transaction. The native reuse check still sees the redemption
            // timestamp and rejects a presentation after the configured grace period.
            var redemption = services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var revision = Guid.NewGuid().ToString("N");
            var changed = await database.Tokens.Where(entry => entry.Id == tokenId && entry.TenantId == tenantId &&
                    entry.SessionId == sessionId && entry.CredentialVersion == version && entry.Status == Statuses.Valid)
                .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.RedemptionDate, redemption)
                    .SetProperty(entry => entry.ConcurrencyToken, revision)
                    .SetProperty(entry => entry.Status, Statuses.Redeemed), cancellationToken);
            database.ChangeTracker.Clear();
            return changed == 1;
        });
    }

    private static string[] ResourceScopes(IEnumerable<string> scopes) =>
        scopes.Where(scope => scope is not (Scopes.OpenId or Scopes.OfflineAccess)).ToArray();

    private static async Task<IResult> ExchangeServiceTokenAsync(HttpContext context, OpenIddictRequest request, IClientRegistry clients)
    {
        var cancellationToken = context.RequestAborted;
        var tenant = context.RequestServices.GetRequiredService<TenantBinding>().TenantId;
        var settings = context.RequestServices.GetRequiredService<IssuerSettings>();
        if (tenant is not { } tenantId || request.ClientId is not { Length: > 0 } clientId ||
            await clients.FindAsync(tenantId, clientId, cancellationToken) is not { } client ||
            !client.Grants.Contains(GrantTypes.TokenExchange, StringComparer.Ordinal))
        {
            return Reject(Errors.InvalidClient);
        }

        if (request.SubjectTokenType != TokenTypeIdentifiers.AccessToken || request.ActorToken is not null ||
            request.HasParameter("target_tenant_id") ||
            request.RequestedTokenType is not (null or TokenTypeIdentifiers.AccessToken) ||
            context.Items[TokenExchangeRouting.SubjectItem] is not ClaimsPrincipal source ||
            source.GetClaim("subject_kind") != "service" ||
            !string.Equals(source.GetClaim(Claims.Subject), $"client:{client.ApplicationId:D}", StringComparison.Ordinal) ||
            !Guid.TryParse(source.GetClaim(IssuerClaims.Tenant), out var sourceTenant) || sourceTenant != tenantId ||
            source.HasClaim(claim => claim.Type == "act") || !ResourceTokenAuthorization.TryReadProofBinding(source, out var proofKey))
        {
            return Reject(Errors.InvalidGrant);
        }

        var audiences = request.GetAudiences();
        var resources = request.GetResources();
        var targets = audiences.Concat(resources).Distinct(StringComparer.Ordinal).ToArray();
        if (targets is not [var target] || string.Equals(target, settings.InternalTenantOperationsAudience, StringComparison.Ordinal) ||
            !source.GetAudiences().Contains(target, StringComparer.Ordinal))
        {
            return Reject(Errors.InvalidTarget);
        }

        var scopes = request.GetScopes();
        var sourceScopes = source.GetScopes();
        if (scopes.IsDefaultOrEmpty || scopes.Any(scope => scope is Scopes.OpenId or Scopes.OfflineAccess ||
            string.Equals(scope, settings.EmployeeSupportScope, StringComparison.Ordinal) ||
            !sourceScopes.Contains(scope, StringComparer.Ordinal) || !client.Scopes.Contains(scope, StringComparer.Ordinal)))
        {
            return Reject(Errors.InvalidScope);
        }

        var audiencesByScope = await clients.ReadScopeAudiencesAsync(tenantId, scopes.ToArray(), cancellationToken);
        if (audiencesByScope.Count != scopes.Length || audiencesByScope.Values.Any(audience => audience != target) ||
            !await AccessTokenFormat.SetAsync(context, tenantId, [target]))
        {
            return Reject(Errors.InvalidTarget);
        }

        var principal = CreateServicePrincipal(tenantId, client.ApplicationId, scopes, target);
        if (source.GetExpirationDate() is not { } expiration ||
            expiration - context.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow() is not { Ticks: > 0 } remaining)
        {
            return Reject(Errors.InvalidGrant);
        }

        principal.SetAccessTokenLifetime(remaining < TimeSpan.FromMinutes(10) ? remaining : TimeSpan.FromMinutes(10));
        if (!await BindProofAsync(context, principal, client.RequireDPoP, proofKey))
        {
            return Reject("invalid_dpop_proof");
        }

        return Results.SignIn(principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static async Task<IResult> IssueServiceTokenAsync(
        HttpContext context, OpenIddictRequest request, IClientRegistry clients)
    {
        // OpenIddict has validated the registered client credential and endpoint/grant permissions.
        var tenant = context.RequestServices.GetRequiredService<TenantBinding>().TenantId;
        var cancellationToken = context.RequestAborted;
        if (tenant is not { } tenantId || request.ClientId is not { Length: > 0 } clientId ||
            await clients.FindAsync(tenantId, clientId, cancellationToken) is not { } client ||
            !client.Grants.Contains(GrantTypes.ClientCredentials, StringComparer.Ordinal))
        {
            return Reject(Errors.InvalidClient);
        }

        var scopes = request.GetScopes();
        if (scopes.IsDefaultOrEmpty || scopes.Any(scope => scope is Scopes.OpenId or Scopes.OfflineAccess ||
            !client.Scopes.Contains(scope, StringComparer.Ordinal)))
        {
            return Reject(Errors.InvalidScope);
        }

        var audiencesByScope = await clients.ReadScopeAudiencesAsync(tenantId, scopes.ToArray(), cancellationToken);
        if (audiencesByScope.Count != scopes.Length ||
            audiencesByScope.Values.Distinct(StringComparer.Ordinal).ToArray() is not [var audience])
        {
            return Reject(Errors.InvalidScope);
        }

        if (!await AccessTokenFormat.SetAsync(context, tenantId, [audience]))
        {
            return Reject(Errors.InvalidScope);
        }

        var principal = CreateServicePrincipal(tenantId, client.ApplicationId, scopes, audience);

        if (!await BindProofAsync(context, principal, client.RequireDPoP, null))
        {
            return Reject("invalid_dpop_proof");
        }

        return Results.SignIn(principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static ClaimsPrincipal CreateServicePrincipal(Guid tenantId, Guid applicationId, IEnumerable<string> scopes, string audience)
    {
        var identity = new ClaimsIdentity(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
        identity.AddClaim(new Claim(Claims.Subject, $"client:{applicationId:D}"));
        identity.AddClaim(new Claim(IssuerClaims.Tenant, tenantId.ToString()));
        identity.AddClaim(new Claim("subject_kind", "service"));
        return new ClaimsPrincipal(identity)
            .SetScopes(scopes)
            .SetResources(audience)
            .SetDestinations(claim => claim.Type is IssuerClaims.Tenant or "subject_kind"
                ? [Destinations.AccessToken]
                : []);
    }

    private static async Task<bool> BindProofAsync(
        HttpContext context, ClaimsPrincipal principal, bool required, string? expectedProofKey, bool requireExistingBinding = false)
    {
        required |= AccessTokenFormat.RequiresProof(context);
        if (required && requireExistingBinding && expectedProofKey is null)
        {
            return false;
        }

        if (!context.Request.Headers.TryGetValue("DPoP", out var header))
        {
            return !required && expectedProofKey is null;
        }

        var services = context.RequestServices;
        var issuer = new Uri(services.GetRequiredService<IssuerSettings>().Issuer);
        var validator = services.GetRequiredService<DPoPProofValidator>();
        if (header.Count != 1 || header[0] is not { } proof ||
            await validator.ValidateAsync(proof, HttpMethods.Post, new Uri(issuer, "/connect/token"), null,
                expectedProofKey, context.RequestAborted) is not { } key)
        {
            return false;
        }

        principal.SetClaim("issuer_dpop_jkt", key);
        context.Items[DPoPTokenType.ItemKey] = key;
        return true;
    }

    private static bool ValidProofKey(string? key)
    {
        if (!BrowserAuthorization.IsS256Challenge(key))
        {
            return false;
        }

        var bytes = WebEncoders.Base64UrlDecode(key!);
        return bytes.Length == 32 && WebEncoders.Base64UrlEncode(bytes) == key;
    }

    private static async Task<bool> AllowsAuthorizationAsync(HttpContext context, BrowserAuthorizationRequest request, SharedSession session)
    {
        var services = context.RequestServices;
        var sessions = services.GetRequiredService<AccountSessions>();
        return BrowserAuthorization.IsBoundToSession(request, session, services.GetRequiredService<TimeProvider>().GetUtcNow()) &&
            sessions.Satisfies(session, AccountBrowserSignIn.Required(services.GetRequiredService<AccountPolicies>(), request), null) &&
            await sessions.IsCurrentAsync(session, context.RequestAborted);
    }

    private static Task<bool> ConsentActiveAsync(HttpContext context, BrowserAuthorizationRequest request,
        SharedSession session, ClientPolicy client)
    {
        var services = context.RequestServices;
        return AccountBrowserSignIn.IsExempt(request, client, services.GetRequiredService<IssuerSettings>())
            ? Task.FromResult(true)
            : services.GetRequiredService<IAccountAuthorizationStore>().IsGrantActiveAsync(new(new(session.TenantId, session.UserId),
                client.ApplicationId, request.RequestId, request.Scopes), context.RequestAborted);
    }

    private static IResult Reject(string error) =>
        Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
        {
            [OpenIddictServerAspNetCoreConstants.Properties.Error] = error,
        }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
}
