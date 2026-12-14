using Microsoft.AspNetCore.Mvc;

namespace IdentityServer.Host.U1;

public sealed class IssuerUiController(IConfiguration configuration, IWebHostEnvironment environment) : ControllerBase
{
    [HttpGet("/signin")]
    [HttpGet("/admin/clients")]
    [HttpGet("/admin/tenant")]
    [HttpGet("/employee/tenants")]
    [HttpGet("/account")]
    [HttpGet("/account/invite")]
    [HttpGet("/account/action")]
    public IActionResult Index()
    {
        var index = Path.Combine(ResolveContentRoot(configuration, environment), "index.html");
        return System.IO.File.Exists(index)
            ? PhysicalFile(index, "text/html; charset=utf-8")
            : StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    internal static string ResolveContentRoot(IConfiguration configuration, IWebHostEnvironment environment) =>
        Path.GetFullPath(configuration["IdentityServer:UiPath"] ??
            (environment.IsDevelopment()
                ? Path.Combine(environment.ContentRootPath, "..", "IdentityServer.Ui", "dist", "browser")
                : Path.Combine(environment.ContentRootPath, "wwwroot")));
}
