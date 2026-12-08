using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Identity;
using IdentityServer.Application.Tenants;
using IdentityServer.Domain.Authorization;
using IdentityServer.Host.U2;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Primitives;
using OpenIddict.Abstractions;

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
        if (context.Request.Query.ContainsKey("request_uri"))
        {
            var query = context.Request.Query;
            var routes = context.RequestServices.GetRequiredService<IPushedAuthorizationRoutes>();
            if (query.Count != 2 || SingleValue(query, "request_uri", 8192) is not { } reference ||
                SingleValue(query, "client_id", 100) is not { } client || await routes.FindAsync(reference) is not { } route ||
                !string.Equals(route.ClientId, client, StringComparison.Ordinal) ||
                await context.RequestServices.GetRequiredService<TenantRoute>()
                    .BindActiveAsync(route.TenantId, context.RequestAborted) is null)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            context.Items[PushedAuthorizationRouting.BrowserReference] = reference;
            await next(context);
            return;
        }

        if (context.Request.Query.ContainsKey("flow"))
        {
            await ContinueAsync(context, state, protection, clock);
            return;
        }

        await BeginAsync(context, state, protection, clock);
    }

    private static async Task BeginAsync(
        HttpContext context, ISharedAuthorizationState state, BrowserFlowProtection protection, TimeProvider clock,
        IQueryCollection? pushedQuery = null, Guid? pushedTenant = null)
    {
        var query = pushedQuery ?? context.Request.Query;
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

        request = pushedTenant is { } tenantId
            ? request with { TenantId = tenantId }
            : await TryHonorHintAsync(context, request, SingleValue(query, "tenant_hint", 63));
        var repeat = await TryReuseSessionAsync(context, request, state, clock);
        request = repeat.Request;
        if (request.Passive && (repeat.Client is null || request.SessionId is null ||
            !AccountBrowserSignIn.IsExempt(request, repeat.Client, context.RequestServices.GetRequiredService<IssuerSettings>())))
        {
            if (repeat.Client is null)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            var error = request.SessionId is null ? "login_required" : "consent_required";
            context.Response.Redirect(QueryHelpers.AddQueryString(request.RedirectUri,
                new Dictionary<string, string?> { ["error"] = error, ["state"] = request.State }));
            return;
        }

        if (!await state.CreateRequestAsync(request))
        {
            throw new SharedStateUnavailableException();
        }

        protection.SetCorrelation(context, request.RequestId, RequestLifetime);
        if (request.Passive && request.SessionId is { } sessionId)
        {
            context.Response.Redirect(QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
            {
                ["flow"] = request.RequestId.ToString("N"), ["proof"] = protection.AuthorizeContinuation(request.RequestId, sessionId),
            }));
            return;
        }

        context.Response.Redirect($"/signin?flow={request.RequestId:N}");
    }

    internal static async Task BeginPushedAsync(HttpContext context, OpenIddictRequest request,
        ISharedAuthorizationState state, TimeProvider clock, string reference)
    {
        var services = context.RequestServices;
        if (await services.GetRequiredService<IPushedAuthorizationRoutes>().ConsumeAsync(reference) is not { } route ||
            services.GetRequiredService<TenantBinding>().TenantId != route.TenantId ||
            !string.Equals(route.ClientId, request.ClientId, StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var values = new Dictionary<string, StringValues>(StringComparer.Ordinal);
        foreach (var parameter in new[] { "client_id", "redirect_uri", "response_type", "response_mode",
            "scope", "code_challenge_method", "code_challenge", "state", "nonce", "dpop_jkt", "prompt", "max_age", "acr_values" })
        {
            if (request.HasParameter(parameter))
            {
                var value = request.GetParameter(parameter);
                values.Add(parameter, parameter == "max_age" ? value.ToString() : (string?)value);
            }
        }

        await BeginAsync(context, state, services.GetRequiredService<BrowserFlowProtection>(), clock,
            new QueryCollection(values), route.TenantId);
    }

    private static async Task<(BrowserAuthorizationRequest Request, ClientPolicy? Client)> TryReuseSessionAsync(
        HttpContext context, BrowserAuthorizationRequest request, ISharedAuthorizationState state, TimeProvider clock)
    {
        var services = context.RequestServices;
        var cancellationToken = context.RequestAborted;
        var session = !request.RequireLogin && request.MaximumAge != TimeSpan.Zero
            ? await BrowserResponses.SignedInSessionAsync(context, state, clock) : null;
        var tenant = request.TenantId ?? session?.TenantId;
        if (tenant is null || await services.GetRequiredService<BrowserAuthorization>()
            .MatchClientAsync(tenant.Value, request, cancellationToken) is not { } client)
        {
            return (request, null);
        }

        request = request with { TenantId = tenant, ApplicationId = client.ApplicationId };
        var policies = services.GetRequiredService<AccountPolicies>();
        if (session is null || session.TenantId != tenant ||
            !services.GetRequiredService<AccountSessions>().Satisfies(session, AccountBrowserSignIn.Required(policies, request), request.MaximumAge))
        {
            return (request, client);
        }

        return (request with { UserId = session.UserId, SessionId = session.SessionId }, client);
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
            await context.RequestServices.GetRequiredService<TenantRoute>().BindActiveAsync(tenantId, context.RequestAborted) is null ||
            !await context.RequestServices.GetRequiredService<AccountSessions>().IsCurrentAsync(session, context.RequestAborted))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        if (request.DeviceVerification is { } device)
        {
            var services = context.RequestServices;
            if (!services.GetRequiredService<AccountSessions>().Satisfies(
                    session, AccountBrowserSignIn.Required(services.GetRequiredService<AccountPolicies>(), request), null) ||
                !await state.ReplaceRequestAsync(request, request with { Status = BrowserRequestStatus.Redeemed }))
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            context.Response.Redirect(QueryHelpers.AddQueryString("/connect/device/verify",
                new Dictionary<string, string?> { ["tenant_hint"] = device.TenantHint, ["user_code"] = device.UserCode }));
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
            (query.ContainsKey("dpop_jkt") && !BrowserAuthorization.IsS256Challenge(SingleValue(query, "dpop_jkt", 43))) ||
            scopes is not { Length: > 0 and <= 20 } || !scopes.Contains("openid"))
        {
            return false;
        }

        var prompts = SingleValue(query, "prompt", 32)?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (prompts.Any(value => value is not ("none" or "login" or "consent")) ||
            prompts.Contains("none") && prompts.Length != 1 ||
            query.ContainsKey("prompt") && prompts.Length == 0)
        {
            return false;
        }

        TimeSpan? maxAge = null;
        if (query.ContainsKey("max_age"))
        {
            var input = SingleValue(query, "max_age", 10);
            if (input is null || !input.All(char.IsAsciiDigit) || !int.TryParse(input, out var seconds))
            {
                return false;
            }

            maxAge = TimeSpan.FromSeconds(seconds);
        }

        var acr = SingleValue(query, "acr_values", 100);
        var assurance = acr switch
        {
            "urn:identityserver:assurance:mfa" => AuthenticationAssurance.MultiFactor,
            "urn:identityserver:assurance:primary" => AuthenticationAssurance.Primary,
            _ => AuthenticationAssurance.Unknown,
        };
        if (query.ContainsKey("acr_values") && assurance == AuthenticationAssurance.Unknown)
        {
            return false;
        }

        request = new(Guid.NewGuid(), clientId, uri, challenge, scopes,
            SingleValue(query, "state", 4096), SingleValue(query, "nonce", 512), expiry)
        {
            Passive = prompts.Contains("none"), RequireLogin = prompts.Contains("login"), RequireConsent = prompts.Contains("consent"),
            MaximumAge = maxAge, RequestedAssurance = assurance,
            DPoPKeyThumbprint = SingleValue(query, "dpop_jkt", 43),
        };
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
