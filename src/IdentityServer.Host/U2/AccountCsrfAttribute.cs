using IdentityServer.Host.U1;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace IdentityServer.Host.U2;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class AccountCsrfAttribute : Attribute, IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var request = context.HttpContext.Request;
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || HttpMethods.IsOptions(request.Method))
        {
            return;
        }

        var validation = context.HttpContext.RequestServices.GetRequiredService<IAntiforgery>();
        if (!await BrowserResponses.HasAntiforgeryAsync(context.HttpContext, validation))
        {
            context.Result = new BadRequestObjectResult(new { error = "form_expired", message = "Refresh the page before submitting the form." });
        }
    }
}
