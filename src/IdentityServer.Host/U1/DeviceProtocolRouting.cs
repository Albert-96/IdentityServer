using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdentityServer.Application.Authorization;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Application.Tenants;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.WebUtilities;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal sealed class AttachUserAuthorization(IServiceProvider services, IHttpContextAccessor accessor) : IOpenIddictServerHandler<ProcessSignInContext>
{
    public ValueTask HandleAsync(ProcessSignInContext context) =>
        context.EndpointType is OpenIddictServerEndpointType.DeviceAuthorization or OpenIddictServerEndpointType.PushedAuthorization ||
        accessor.HttpContext?.Items.ContainsKey(IdentityServer.Host.U4.EmployeeSupportExchange.PendingSupport) == true
            ? ValueTask.CompletedTask
            : ActivatorUtilities.CreateInstance<OpenIddictServerHandlers.AttachAuthorization>(services).HandleAsync(context);
}

internal sealed class DeviceProtocolRouting(
    TenantRoute route,
    TenantDiscovery discovery,
    TenantBinding binding,
    IHttpContextAccessor accessor,
    IServiceProvider services,
    TimeProvider clock)
    : IOpenIddictServerHandler<ValidateDeviceAuthorizationRequestContext>,
      IOpenIddictServerHandler<ValidateEndUserVerificationRequestContext>,
      IOpenIddictServerHandler<HandleDeviceAuthorizationRequestContext>,
      IOpenIddictServerHandler<ApplyDeviceAuthorizationResponseContext>
{
    internal const string TransactionClaim = "issuer_device_transaction";
    internal static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    internal static readonly object ApprovedPollItem = new();
    private static readonly object TransactionItem = new();

    public async ValueTask HandleAsync(ValidateDeviceAuthorizationRequestContext context)
    {
        if (!await BindAsync(context.Request, context.CancellationToken))
        {
            context.Reject(Errors.InvalidClient);
        }
    }

    public async ValueTask HandleAsync(ValidateEndUserVerificationRequestContext context)
    {
        if (!await BindAsync(context.Request, context.CancellationToken) || binding.TenantId is not { } tenantId)
        {
            context.Reject(Errors.InvalidRequest);
        }
        else if (!string.IsNullOrEmpty(context.Request.UserCode) && !await services
            .GetRequiredService<ISharedAuthorizationState>().AllowAttemptAsync("device-verify", tenantId,
                accessor.HttpContext?.Connection.RemoteIpAddress?.ToString() ?? "unknown", 30, TimeSpan.FromMinutes(1)))
        {
            context.Reject(Errors.TemporarilyUnavailable);
        }
    }

    public async ValueTask HandleAsync(HandleDeviceAuthorizationRequestContext context)
    {
        if (binding.TenantId is not { } tenantId || context.Request.ClientId is not { } clientId ||
            await services.GetRequiredService<IClientRegistry>().FindAsync(tenantId, clientId, context.CancellationToken) is not { } client ||
            !client.Grants.Contains(GrantTypes.DeviceCode, StringComparer.Ordinal) ||
            accessor.HttpContext is not { } http)
        {
            context.Reject(Errors.InvalidClient);
            return;
        }

        var scopes = context.Request.GetScopes();
        var shared = services.GetRequiredService<ISharedAuthorizationState>();
        var address = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        if (!await shared.AllowAttemptAsync("device", tenantId, $"{client.ApplicationId:N}:{address}", 20, TimeSpan.FromMinutes(1)))
        {
            context.Reject(Errors.TemporarilyUnavailable);
            return;
        }

        var requested = scopes.Where(scope => scope != Scopes.OpenId).ToArray();
        var allowed = await services.GetRequiredService<IClientRegistry>()
            .ReadScopeAudiencesAsync(tenantId, requested, context.CancellationToken);
        var resources = allowed.Values.Distinct(StringComparer.Ordinal).ToArray();
        if (scopes.Contains(Scopes.OfflineAccess) || requested.Length != allowed.Count ||
            resources.Length > 1 || !await AccessTokenFormat.SetAsync(http, tenantId, resources))
        {
            context.Reject(Errors.InvalidScope);
            return;
        }

        string? proofBinding = null;
        if (http.Request.Headers.TryGetValue("DPoP", out var header))
        {
            var target = new Uri(new Uri(services.GetRequiredService<IssuerSettings>().Issuer), "/connect/device");
            if (header.Count != 1 || header[0] is not { } proof ||
                await services.GetRequiredService<DPoPProofValidator>().ValidateAsync(proof, HttpMethods.Post,
                    target, null, null, context.CancellationToken) is not { } key)
            {
                context.Reject("invalid_dpop_proof");
                return;
            }

            proofBinding = key;
        }
        else if (client.RequireDPoP || AccessTokenFormat.RequiresProof(http))
        {
            context.Reject("invalid_dpop_proof");
            return;
        }

        var now = clock.GetUtcNow();
        var transaction = new DeviceAuthorizationTransaction
        {
            TenantId = tenantId,
            TransactionId = Guid.NewGuid(),
            ClientId = clientId,
            Scope = scopes.ToArray(),
            Audience = allowed.Values.FirstOrDefault(),
            ProofBinding = proofBinding,
            ExpiresAt = now + Lifetime,
            NextPollAt = now.AddSeconds(5),
            PollIntervalSeconds = 5,
        };
        http.Items[TransactionItem] = transaction;
        var identity = new ClaimsIdentity();
        identity.AddClaim(new Claim(TransactionClaim, transaction.TransactionId.ToString()));
        identity.AddClaim(new Claim(IssuerClaims.Tenant, tenantId.ToString()));
        context.SignIn(new ClaimsPrincipal(identity).SetScopes(scopes).SetPresenters(clientId));
    }

    public async ValueTask HandleAsync(ApplyDeviceAuthorizationResponseContext context)
    {
        if (accessor.HttpContext?.Items[TransactionItem] is not DeviceAuthorizationTransaction transaction ||
            context.Response.UserCode is not { } userCode || context.Response.DeviceCode is null ||
            context.Request is not { } request || (string?)request.GetParameter("tenant_hint") is not { } tenantHint)
        {
            return;
        }

        transaction.UserCode = UserCodeDigest(userCode);
        var store = services.GetRequiredService<DeviceAuthorizationStore>();
        var tokens = services.GetRequiredService<IOpenIddictTokenManager>();
        await store.CreateAsync(transaction, context.CancellationToken);
        if (await tokens.FindByReferenceIdAsync(context.Response.DeviceCode, context.CancellationToken) is not { } token)
        {
            throw new InvalidOperationException("Device authorization requires a durable device token entry.");
        }

        var descriptor = new OpenIddictTokenDescriptor();
        await tokens.PopulateAsync(descriptor, token, context.CancellationToken);
        descriptor.Properties[TransactionClaim] = JsonSerializer.SerializeToElement(transaction.TransactionId);
        await tokens.UpdateAsync(token, descriptor, context.CancellationToken);
        context.Response.VerificationUri = QueryHelpers.AddQueryString(context.Response.VerificationUri!, "tenant_hint", tenantHint);
        context.Response.VerificationUriComplete = QueryHelpers.AddQueryString(
            context.Response.VerificationUri, Parameters.UserCode, userCode);
        context.Response.SetParameter("interval", transaction.PollIntervalSeconds);
    }

    internal static string UserCodeDigest(string value) => Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(value.Replace("-", "", StringComparison.Ordinal).ToUpperInvariant())));

    // Keep device and grant identities distinct for C09 pagination while deriving
    // the same grant identifier from the durable protocol transaction on each request.
    internal static Guid GrantId(Guid transactionId)
    {
        Span<byte> bytes = stackalloc byte[16];
        transactionId.TryWriteBytes(bytes);
        bytes[0] ^= 0x80;
        return new Guid(bytes);
    }

    private async Task<bool> BindAsync(OpenIddictRequest request, CancellationToken cancellationToken) =>
        (string?)request.GetParameter("tenant_hint") is { Length: > 0 and <= 63 } hint &&
        await discovery.FindActiveSlugAsync(hint, cancellationToken) is { } tenant &&
        await route.BindActiveAsync(tenant.TenantId, cancellationToken) is not null;
}
