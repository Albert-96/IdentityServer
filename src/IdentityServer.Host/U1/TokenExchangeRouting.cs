using Microsoft.AspNetCore.Http;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Infrastructure.Persistence;
using OpenIddict.Abstractions;
using OpenIddict.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace IdentityServer.Host.U1;

internal sealed class ValidateExchangeTargets(IServiceProvider services) : IOpenIddictServerHandler<ValidateTokenRequestContext>
{
    public async ValueTask HandleAsync(ValidateTokenRequestContext context)
    {
        if (!context.Request.IsTokenExchangeGrantType())
        {
            if (!context.Options.DisableAudienceValidation)
            {
                await ActivatorUtilities.CreateInstance<OpenIddictServerHandlers.Exchange.ValidateAudiences>(services).HandleAsync(context);
            }

            if (!context.IsRejected && !context.Options.DisableResourceValidation)
            {
                await ActivatorUtilities.CreateInstance<OpenIddictServerHandlers.Exchange.ValidateResources>(services).HandleAsync(context);
            }

            return;
        }

        var targets = context.Request.GetAudiences().Concat(context.Request.GetResources())
            .Distinct(StringComparer.Ordinal).ToArray();
        var settings = services.GetRequiredService<IssuerSettings>();
        if (IdentityServer.Host.U4.EmployeeSupportExchange.IsRequested(context.Request, settings))
        {
            if (!IdentityServer.Host.U4.EmployeeSupportExchange.HasExpectedRequest(context.Request, settings) ||
                services.GetRequiredService<TenantBinding>().TenantId != settings.ProductTenantId)
            {
                context.Reject(Errors.InvalidTarget);
            }

            return;
        }

        if (targets is not [var target] || services.GetRequiredService<TenantBinding>().TenantId is not { } tenantId ||
            string.Equals(target, settings.InternalTenantOperationsAudience, StringComparison.Ordinal))
        {
            context.Reject(Errors.InvalidTarget);
            return;
        }

        var scopes = context.Request.GetScopes();
        if (scopes.IsDefaultOrEmpty)
        {
            context.Reject(Errors.InvalidScope);
            return;
        }

        var registered = await services.GetRequiredService<IClientRegistry>()
            .ReadScopeAudiencesAsync(tenantId, scopes.ToArray(), context.CancellationToken);
        if (registered.Count != scopes.Length || registered.Values.Any(audience => !string.Equals(audience, target, StringComparison.Ordinal)))
        {
            context.Reject(Errors.InvalidTarget);
        }
    }
}

internal sealed class TokenExchangeRouting(IHttpContextAccessor accessor)
    : IOpenIddictServerHandler<HandleTokenRequestContext>,
      IOpenIddictServerHandler<ApplyTokenResponseContext>
{
    internal static readonly object SubjectItem = new();

    public ValueTask HandleAsync(HandleTokenRequestContext context)
    {
        if (context.Request.IsTokenExchangeGrantType() && accessor.HttpContext is { } http)
        {
            http.Items[SubjectItem] = context.SubjectTokenPrincipal;
        }

        return default;
    }

    public ValueTask HandleAsync(ApplyTokenResponseContext context)
    {
        if (context.Request?.IsTokenExchangeGrantType() == true && context.Response.AccessToken is not null)
        {
            context.Response.SetParameter("issued_token_type", TokenTypeIdentifiers.AccessToken);
        }

        return default;
    }
}
