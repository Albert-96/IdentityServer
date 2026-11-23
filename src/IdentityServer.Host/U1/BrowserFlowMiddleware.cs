using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Authorization;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;

namespace IdentityServer.Host.U1;

internal sealed class BrowserFlowMiddleware(RequestDelegate next)
{
    public const string RequestItem = "IdentityServer.BrowserRequest";
    private static readonly TimeSpan RequestLifetime = TimeSpan.FromMinutes(10);

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path != "/connect/authorize" || !HttpMethods.IsGet(context.Request.Method))
        {
            await next(context);
            return;
        }

        var state = context.RequestServices.GetRequiredService<ISharedAuthorizationState>();
        var protection = context.RequestServices.GetRequiredService<BrowserFlowProtection>();
        var clock = context.RequestServices.GetRequiredService<TimeProvider>();
        context.Response.Headers.CacheControl = "no-store";
        if (context.Request.Query.ContainsKey("flow"))
        {
            await ContinueAsync(context, state, protection, clock);
            return;
        }

        await BeginAsync(context, state, protection, clock);
    }

    private static async Task BeginAsync(
        HttpContext context, ISharedAuthorizationState state, BrowserFlowProtection protection, TimeProvider clock)
    {
        var query = context.Request.Query;
        var address = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!await state.AllowAttemptAsync("start", Guid.Empty, address, 60, TimeSpan.FromMinutes(1)))
        {
            context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            return;
        }

        if (!TryCreateRequest(query, clock.GetUtcNow() + RequestLifetime, out var request))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        request = await TryHonorHintAsync(context, request, SingleValue(query, "tenant_hint", 63));
        if (!await state.CreateRequestAsync(request))
        {
            throw new SharedStateUnavailableException();
        }

        protection.SetCorrelation(context, request.RequestId, RequestLifetime);
        context.Response.Redirect($"/signin?flow={request.RequestId:N}");
    }

    private async Task ContinueAsync(
        HttpContext context, ISharedAuthorizationState state, BrowserFlowProtection protection, TimeProvider clock)
    {
        if (!Guid.TryParse(SingleValue(context.Request.Query, "flow", 36), out var flowId) ||
            !protection.IsCorrelated(context, flowId) ||
            SingleValue(context.Request.Query, "proof", 1024) is not { } proof ||
            await state.GetRequestAsync(flowId) is not { TenantId: { } tenantId, SessionId: { } sessionId } request ||
            !protection.IsAuthorizedContinuation(flowId, sessionId, proof) ||
            !request.IsPending(clock.GetUtcNow()))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var signedIn = await context.AuthenticateAsync(IssuerClaims.CookieScheme);
        if (signedIn.Principal is null ||
            !IssuerClaims.TryReadSession(signedIn.Principal, out var cookieTenant, out var user, out var cookieSession) ||
            cookieTenant != tenantId || cookieSession != sessionId || request.UserId != user ||
            await state.GetSessionAsync(tenantId, sessionId) is not { } session ||
            !BrowserAuthorization.IsBoundToSession(request, session, clock.GetUtcNow()) ||
            await context.RequestServices.GetRequiredService<TenantRoute>().BindActiveAsync(tenantId, context.RequestAborted) is null)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        context.Items[RequestItem] = request;
        context.Request.QueryString = RebuildQuery(request);
        await next(context);
    }

    private static async Task<BrowserAuthorizationRequest> TryHonorHintAsync(
        HttpContext context, BrowserAuthorizationRequest request, string? hint)
    {
        var services = context.RequestServices;
        if (hint is null ||
            await services.GetRequiredService<TenantDiscovery>().FindActiveSlugAsync(hint, context.RequestAborted) is not { } tenant ||
            await services.GetRequiredService<TenantRoute>().BindActiveAsync(tenant.TenantId, context.RequestAborted) is null)
        {
            return request;
        }

        var client = await services.GetRequiredService<BrowserAuthorization>().MatchClientAsync(tenant.TenantId, request, context.RequestAborted);
        return client is null ? request : request with { TenantId = tenant.TenantId, ApplicationId = client.ApplicationId };
    }

    private static bool TryCreateRequest(
        IQueryCollection query, DateTimeOffset expiry, out BrowserAuthorizationRequest request)
    {
        request = null!;
        var scopes = SingleValue(query, "scope", 2048)?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (SingleValue(query, "client_id", 100) is not { } clientId ||
            SingleValue(query, "redirect_uri", 2048) is not { } uri || !RegisterClient.IsExactHttpsUri(uri) ||
            SingleValue(query, "response_type", 16) != "code" ||
            (query.ContainsKey("response_mode") && SingleValue(query, "response_mode", 16) != "query") ||
            SingleValue(query, "code_challenge_method", 16) != "S256" ||
            SingleValue(query, "code_challenge", 43) is not { } challenge || !BrowserAuthorization.IsS256Challenge(challenge) ||
            (query.ContainsKey("state") && SingleValue(query, "state", 4096) is null) ||
            (query.ContainsKey("nonce") && SingleValue(query, "nonce", 512) is null) ||
            scopes is not { Length: > 0 and <= 20 } || !scopes.Contains("openid"))
        {
            return false;
        }

        request = new(Guid.NewGuid(), clientId, uri, challenge, scopes,
            SingleValue(query, "state", 4096), SingleValue(query, "nonce", 512), expiry);
        return true;
    }

    private static QueryString RebuildQuery(BrowserAuthorizationRequest request)
    {
        var original = new Dictionary<string, string?>
        {
            ["client_id"] = request.ClientId,
            ["redirect_uri"] = request.RedirectUri,
            ["response_type"] = "code",
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = request.CodeChallenge,
            ["scope"] = string.Join(' ', request.Scopes),
        };
        if (request.State is not null)
        {
            original["state"] = request.State;
        }

        if (request.Nonce is not null)
        {
            original["nonce"] = request.Nonce;
        }

        return QueryString.Create(original);
    }

    private static string? SingleValue(IQueryCollection query, string parameter, int maxLength) =>
        query.TryGetValue(parameter, out var value) && value.Count == 1 &&
        value[0] is { Length: > 0 } text && text.Length <= maxLength ? text : null;
}
