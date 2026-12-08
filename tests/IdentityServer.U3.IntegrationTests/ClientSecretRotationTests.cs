using System.Net;
using System.Net.Http.Json;
using IdentityServer.Application.ClientRegistry;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.U1.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.U3.IntegrationTests;

public sealed class ClientSecretRotationTests : IAsyncLifetime
{
    private const string ClientId = "rotation-service";
    private const string ClientPath = "/api/u1/admin/clients/" + ClientId;
    private readonly LocalIssuer issuer = new();

    public Task InitializeAsync() => issuer.StartAsync(configuration: new Dictionary<string, string>
    {
        ["IdentityServer__ClientCredentialOverlap"] = "00:05:00",
    });

    public Task DisposeAsync() => issuer.DisposeAsync().AsTask();

    [Fact]
    public async Task RotationIsVersionedAndOneTimeAndRecoveryPreservesTheOriginalPredecessorDeadline()
    {
        var cookies = new CookieContainer();
        using var admin = new IssuerHttp(issuer.BaseUri, cookies);
        const string adminSession = "/api/u1/admin/session";
        using var login = await admin.PostAsync(adminSession,
            new { organization = issuer.Organization, email = issuer.Email, password = issuer.Password },
            await admin.GetTokenAsync(adminSession));
        login.EnsureSuccessStatusCode();
        using var registration = await admin.PostAsync("/api/u1/admin/clients", new
        {
            clientId = ClientId,
            displayName = "Rotation service",
            redirectUris = Array.Empty<string>(),
            postLogoutRedirectUris = Array.Empty<string>(),
            grant = "client_credentials",
            profile = "service",
            scopes = new[] { issuer.Scope },
        }, await admin.GetTokenAsync(adminSession));
        using var registered = await IssuerHttp.ReadJsonAsync(registration);
        var oldSecret = registered.RootElement.GetProperty("clientSecret").GetString()!;
        using var withoutPermission = await admin.GetAsync(ClientPath);
        Assert.Equal(HttpStatusCode.Forbidden, withoutPermission.StatusCode);
        await using (var database = issuer.TenantDatabase())
        {
            var grant = await database.AdminRoleGrants.SingleAsync();
            database.Entry(grant).Property(item => item.Permissions).CurrentValue =
                [AdminRoleGrant.RegisterClient, AdminRoleGrant.ManageClientCredentials];
            await database.SaveChangesAsync();
        }

        using var client = new HttpClient(new HttpClientHandler { CookieContainer = cookies }) { BaseAddress = new Uri(issuer.BaseUri) };
        var csrf = await admin.GetTokenAsync(adminSession);
        using var initial = await admin.GetAsync(ClientPath);
        var initialVersion = initial.Headers.ETag!.Tag;
        var rotationId = Guid.NewGuid();
        using var badVersion = await ChangeAsync("rotate-secret", "\"stale\"", Guid.NewGuid());
        Assert.Equal(HttpStatusCode.PreconditionFailed, badVersion.StatusCode);

        var repeated = await Task.WhenAll(ChangeAsync("rotate-secret", initialVersion, rotationId),
            ChangeAsync("rotate-secret", initialVersion, rotationId));
        using var first = repeated[0];
        using var second = repeated[1];
        var rotated = Assert.Single(repeated, response => response.IsSuccessStatusCode);
        var duplicate = Assert.Single(repeated, response => !response.IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Contains("credential_operation_already_recorded", await duplicate.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.True(rotated.Headers.CacheControl?.NoStore == true);
        using var rotation = await IssuerHttp.ReadJsonAsync(rotated);
        var lostSecret = rotation.RootElement.GetProperty("clientSecret").GetString()!;
        var overlap = rotation.RootElement.GetProperty("previousSecretExpiresAt").GetDateTimeOffset();
        Assert.Equal(rotationId, rotation.RootElement.GetProperty("credentialOperationId").GetGuid());
        using var reconciliation = await admin.GetAsync(ClientPath + $"?credentialOperationId={rotationId:D}");
        using var reconciled = await IssuerHttp.ReadJsonAsync(reconciliation);
        Assert.False(reconciled.RootElement.TryGetProperty("clientSecret", out _));
        Assert.True(reconciled.RootElement.GetProperty("queriedOperation").GetProperty("recoveryEligible").GetBoolean());
        Assert.True(await CanAuthenticateAsync(oldSecret));
        Assert.True(await CanAuthenticateAsync(lostSecret));

        using var recovered = await ChangeAsync("recover-secret", reconciliation.Headers.ETag!.Tag, Guid.NewGuid(), rotationId);
        Assert.True(recovered.IsSuccessStatusCode, (await recovered.Content.ReadAsStringAsync()) + issuer.Diagnostics);
        using var recovery = await IssuerHttp.ReadJsonAsync(recovered);
        var replacement = recovery.RootElement.GetProperty("clientSecret").GetString()!;
        Assert.Equal(overlap, recovery.RootElement.GetProperty("previousSecretExpiresAt").GetDateTimeOffset());
        Assert.False(await CanAuthenticateAsync(lostSecret));
        Assert.True(await CanAuthenticateAsync(oldSecret));
        Assert.True(await CanAuthenticateAsync(replacement));

        using var superseded = await ChangeAsync("recover-secret", recovered.Headers.ETag!.Tag, Guid.NewGuid(), rotationId);
        Assert.Equal(HttpStatusCode.Conflict, superseded.StatusCode);
        await using (var database = issuer.TenantDatabase())
        {
            var expired = await database.ClientCredentials.SingleAsync(credential =>
                credential.Status == ClientCredentialStatus.Overlap);
            expired.ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(-1);
            await database.SaveChangesAsync();
        }

        Assert.False(await CanAuthenticateAsync(oldSecret));
        Assert.True(await CanAuthenticateAsync(replacement));

        async Task<HttpResponseMessage> ChangeAsync(string action, string version, Guid operationId, Guid? lost = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{ClientPath}/{action}");
            request.Headers.Add("X-CSRF-Token", csrf);
            request.Headers.TryAddWithoutValidation("If-Match", version);
            request.Headers.Add("Credential-Operation-Id", operationId.ToString("D"));
            if (lost is { } lostOperationId)
            {
                request.Content = JsonContent.Create(new { lostOperationId });
            }

            return await client.SendAsync(request);
        }

        async Task<bool> CanAuthenticateAsync(string secret)
        {
            using var result = await admin.PostFormAsync("/connect/token", new Dictionary<string, string>
            {
                ["client_id"] = ClientId, ["client_secret"] = secret, ["tenant_hint"] = issuer.Organization,
                ["scope"] = issuer.Scope, ["grant_type"] = "client_credentials",
            });
            return result.IsSuccessStatusCode;
        }
    }
}
