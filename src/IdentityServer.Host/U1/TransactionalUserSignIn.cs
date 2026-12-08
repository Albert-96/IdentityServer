using System.Security.Claims;
using IdentityServer.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Server.AspNetCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.Host.U1;

internal sealed class TransactionalUserSignIn(ClaimsPrincipal principal, Func<Task<bool>>? prepare = null) : IResult
{
    public async Task ExecuteAsync(HttpContext context)
    {
        var database = context.RequestServices.GetRequiredService<TenantDbContext>();
        var cancellationToken = context.RequestAborted;
        var response = context.Response;
        var transport = response.Body;
        // OpenIddict writes the protocol response during SignInAsync. Keep it
        // private until the entire tenant authorization transaction commits.
        await using var staging = new MemoryStream();
        await using var transaction = await database.Database.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted,
            cancellationToken);
        try
        {
            response.Body = staging;
            if (prepare is not null && !await prepare())
            {
                await transaction.RollbackAsync(cancellationToken);
                database.ChangeTracker.Clear();
                await Results.Forbid(new AuthenticationProperties(new Dictionary<string, string?>
                {
                    [OpenIddictServerAspNetCoreConstants.Properties.Error] = Errors.InvalidGrant,
                }), [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]).ExecuteAsync(context);
            }
            else
            {
                await Results.SignIn(principal, authenticationScheme: OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)
                    .ExecuteAsync(context);
                if (response.StatusCode >= StatusCodes.Status400BadRequest)
                {
                    await transaction.RollbackAsync(cancellationToken);
                    database.ChangeTracker.Clear();
                }
                else
                {
                    await transaction.CommitAsync(cancellationToken);
                }
            }
        }
        catch
        {
            if (!response.HasStarted)
            {
                response.Clear();
            }

            throw;
        }
        finally
        {
            response.Body = transport;
        }

        staging.Position = 0;
        await staging.CopyToAsync(transport, cancellationToken);
    }
}
