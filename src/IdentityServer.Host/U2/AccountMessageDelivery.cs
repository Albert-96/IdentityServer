using System.Net.Http.Headers;
using System.Text.Json;
using IdentityServer.Application.Identity;
using IdentityServer.Host.U1;
using Microsoft.Extensions.Options;

namespace IdentityServer.Host.U2;

internal sealed class AccountMessageDelivery(HttpClient client, IOptions<AccountModuleOptions> accountSettings,
    IssuerSettings issuer) : IAccountMessageSender
{
    public async Task<AccountDeliveryStatus> DeliverAsync(AccountMessage message, CancellationToken cancellationToken)
    {
        var options = accountSettings.Value;
        if (!Uri.TryCreate(options.MessageEndpoint, UriKind.Absolute, out var endpoint) ||
            endpoint.Scheme != Uri.UriSchemeHttps || endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0 ||
            string.IsNullOrWhiteSpace(options.MessageAccessToken))
        {
            return Report(AccountDeliveryStatus.Unavailable);
        }

        var path = message.Kind == AccountMessageKind.Invitation ? "/account/invite" : "/account/action";
        var browserLink = new UriBuilder(new Uri(new Uri(issuer.Issuer), path))
        {
            Fragment = Uri.EscapeDataString(JsonSerializer.Serialize(new { message.Kind, message.Action })),
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.MessageAccessToken);
        request.Headers.Add("Idempotency-Key", message.DeliveryId.ToString("N"));
        request.Content = JsonContent.Create(new { message.Kind, message.Recipient, Link = browserLink.Uri.AbsoluteUri, message.ExpiresAt });
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return Report(AccountDeliveryStatus.Accepted);
            }

            return Report((int)response.StatusCode is >= 400 and < 500 and not (408 or 429)
                ? AccountDeliveryStatus.Rejected : AccountDeliveryStatus.Unavailable);
        }
        catch (HttpRequestException)
        {
            return Report(AccountDeliveryStatus.Unavailable);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Report(AccountDeliveryStatus.Unavailable);
        }
    }

    private static AccountDeliveryStatus Report(AccountDeliveryStatus status)
    {
        AccountDiagnostics.Dependency("account-message", status.ToString());
        return status;
    }
}
