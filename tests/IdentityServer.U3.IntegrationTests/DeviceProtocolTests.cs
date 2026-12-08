using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using IdentityServer.Application.Authorization;
using IdentityServer.Domain.Authorization;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using IdentityServer.U1.Fixtures;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.U3.IntegrationTests;

public sealed class DeviceProtocolTests : IAsyncLifetime
{
    private const string Grant = "urn:ietf:params:oauth:grant-type:device_code";
    private const string Client = "u3-device";
    private readonly LocalIssuer issuer = new();

    public Task InitializeAsync() => issuer.StartAsync();
    public Task DisposeAsync() => issuer.DisposeAsync().AsTask();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RegisteredDevicePollsPendingThenExchangesApprovedCodeOnce(bool freshSignIn)
    {
        const string adminSession = "/api/u1/admin/session";
        using var browser = new IssuerHttp(issuer.BaseUri);
        using var login = await browser.PostAsync(adminSession,
            new { organization = issuer.Organization, email = issuer.Email, password = issuer.Password },
            await browser.GetTokenAsync(adminSession));
        login.EnsureSuccessStatusCode();
        using var registration = await browser.PostAsync("/api/u1/admin/clients", new
        {
            clientId = Client,
            displayName = "U3 test device",
            redirectUris = Array.Empty<string>(),
            postLogoutRedirectUris = Array.Empty<string>(),
            grant = Grant,
            profile = "device",
            scopes = new[] { "openid", issuer.Scope },
        }, await browser.GetTokenAsync(adminSession));
        Assert.True(registration.IsSuccessStatusCode, await registration.Content.ReadAsStringAsync());

        using var device = new IssuerHttp(issuer.BaseUri);
        using var proofKey = freshSignIn ? null : ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var initial = new Dictionary<string, string>
        {
            ["client_id"] = Client,
            ["tenant_hint"] = issuer.Organization,
            ["scope"] = $"openid {issuer.Scope}",
        };
        if (proofKey is not null)
        {
            await using var database = issuer.TenantDatabase();
            await database.ApiResources.Where(resource => resource.Name == issuer.Audience)
                .ExecuteUpdateAsync(set => set.SetProperty(resource => resource.RequireDPoP, true));
            using var noProof = await device.PostFormAsync("/connect/device", initial);
            Assert.Equal(HttpStatusCode.BadRequest, noProof.StatusCode);
            Assert.Contains("invalid_dpop_proof", await noProof.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        using var started = await SendDeviceAsync("/connect/device", initial, proofKey);
        Assert.True(started.IsSuccessStatusCode, (await started.Content.ReadAsStringAsync()) + issuer.Diagnostics);
        using var authorization = await IssuerHttp.ReadJsonAsync(started);
        var deviceCode = authorization.RootElement.GetProperty("device_code").GetString()!;
        var userCode = authorization.RootElement.GetProperty("user_code").GetString()!;
        var verify = new Uri(authorization.RootElement.GetProperty("verification_uri_complete").GetString()!).PathAndQuery;
        var poll = new Dictionary<string, string>
        {
            ["grant_type"] = Grant,
            ["device_code"] = deviceCode,
            ["client_id"] = Client,
            ["tenant_hint"] = issuer.Organization,
        };
        await Task.Delay(TimeSpan.FromSeconds(5.1));
        using var pending = await SendDeviceAsync("/connect/token", poll, proofKey);
        Assert.Contains("authorization_pending", await pending.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        using var freshBrowser = new IssuerHttp(issuer.BaseUri);
        var verifier = freshSignIn ? freshBrowser : browser;
        if (freshSignIn)
        {
            using var start = await verifier.GetAsync(verify);
            Assert.Equal(HttpStatusCode.Redirect, start.StatusCode);
            Assert.NotNull(start.Headers.Location);
            Assert.StartsWith("/signin?flow=", start.Headers.Location.OriginalString);
            var flow = QueryHelpers.ParseQuery(start.Headers.Location.OriginalString.Split('?')[1])["flow"];
            var interaction = $"/api/u1/signin/{flow}";
            using var signIn = await verifier.PostAsync(interaction + "/credentials",
                new { email = issuer.Email, password = issuer.Password }, await verifier.GetTokenAsync(interaction));
            Assert.True(signIn.IsSuccessStatusCode, (await signIn.Content.ReadAsStringAsync()) + issuer.Diagnostics);
            using var signInResult = await IssuerHttp.ReadJsonAsync(signIn);
            Assert.Equal("redirect", signInResult.RootElement.GetProperty("stage").GetString());
            using var continuation = await verifier.GetAsync(signInResult.RootElement.GetProperty("next").GetString()!);
            Assert.Equal(HttpStatusCode.Redirect, continuation.StatusCode);
            verify = continuation.Headers.Location!.OriginalString;
            Assert.StartsWith("/connect/device/verify?", verify);
        }

        using var form = await verifier.GetAsync(verify);
        var html = await form.Content.ReadAsStringAsync();
        Assert.True(form.IsSuccessStatusCode, html + issuer.Diagnostics);
        var proof = Regex.Match(html, """name="(?<name>[^"]+)" value="(?<value>[^"]+)">""");
        Assert.True(proof.Success);
        var confirmation = Regex.Match(html, """name="confirmation" value="(?<value>[^"]+)">""");
        Assert.True(confirmation.Success);
        var decision = new Dictionary<string, string>
        {
            ["tenant_hint"] = issuer.Organization,
            ["user_code"] = userCode,
            ["decision"] = "approve",
            ["confirmation"] = WebUtility.HtmlDecode(confirmation.Groups["value"].Value),
            [proof.Groups["name"].Value] = WebUtility.HtmlDecode(proof.Groups["value"].Value),
        };
        if (freshSignIn)
        {
            await using var database = issuer.TenantDatabase();
            await database.Database.ExecuteSqlRawAsync("""
                ALTER TABLE [OpenIddictAuthorizations] WITH NOCHECK ADD CONSTRAINT [CK_U3_Test_DenyDeviceGrant]
                CHECK ([Type] <> 'permanent')
                """);
            try
            {
                using var failed = await verifier.PostFormAsync("/connect/device/verify", decision);
                Assert.False(failed.IsSuccessStatusCode);
                var pendingTransaction = await database.DeviceAuthorizations.AsNoTracking().SingleAsync();
                Assert.Equal(DeviceAuthorizationStatus.Pending, pendingTransaction.Status);
                Assert.Null(pendingTransaction.UserId);
                Assert.Empty(await database.Grants.AsNoTracking().ToListAsync());
            }
            finally
            {
                await database.Database.ExecuteSqlRawAsync("""
                    ALTER TABLE [OpenIddictAuthorizations] DROP CONSTRAINT [CK_U3_Test_DenyDeviceGrant]
                    """);
            }
        }

        using var approved = await verifier.PostFormAsync("/connect/device/verify", decision);
        Assert.True(approved.IsSuccessStatusCode, (await approved.Content.ReadAsStringAsync()) + issuer.Diagnostics);

        await Task.Delay(TimeSpan.FromSeconds(5.1));
        if (proofKey is not null)
        {
            using var wrongKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            using var wrongProof = await SendDeviceAsync("/connect/token", poll, wrongKey);
            Assert.Equal(HttpStatusCode.BadRequest, wrongProof.StatusCode);
            Assert.Contains("invalid_dpop_proof", await wrongProof.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        using var granted = await SendDeviceAsync("/connect/token", poll, proofKey);
        Assert.True(granted.IsSuccessStatusCode, (await granted.Content.ReadAsStringAsync()) + issuer.Diagnostics);
        using var tokens = await IssuerHttp.ReadJsonAsync(granted);
        Assert.True(tokens.RootElement.TryGetProperty("access_token", out _));
        if (proofKey is not null)
        {
            Assert.Equal("DPoP", tokens.RootElement.GetProperty("token_type").GetString());
        }

        using var reused = await SendDeviceAsync("/connect/token", poll, proofKey);
        Assert.Equal(HttpStatusCode.BadRequest, reused.StatusCode);
        if (freshSignIn)
        {
            await AssertDevicePrivacyAsync();
        }

        Task<HttpResponseMessage> SendDeviceAsync(string path, IReadOnlyDictionary<string, string> parameters, ECDsa? key) =>
            device.PostFormAsync(path, parameters, key is null ? null : ProtectedResourceTests.Proof(key,
                HttpMethod.Post, new Uri(new Uri(issuer.BaseUri), path)));
    }

    private async Task AssertDevicePrivacyAsync()
    {
        await using var database = issuer.TenantDatabase();
        var user = await database.Users.AsNoTracking().SingleAsync();
        var clock = DateTimeOffset.UtcNow;
        var binding = Binding(database, issuer.TenantId);
        var privacy = new AuthorizationSubjectData(database, binding);
        var request = new VerifiedSubjectRequest(Guid.NewGuid(), issuer.TenantId, user.UserId);
        var exported = await privacy.ExportAsync(request, null, CancellationToken.None);
        var device = Assert.Single(exported.Records, record => record.Kind == "device");
        Assert.Equal("consumed", device.Status);
        Assert.Contains(exported.Records, record => record.Kind == "grant");
        Assert.Contains(exported.Records, record => record.Kind == "token");

        await using var other = issuer.TenantDatabase(issuer.OtherTenantId);
        other.Users.Add(new TenantUser(issuer.OtherTenantId, user.UserId, "same-subject@example.test",
            "same-subject", UserStatus.Active, AccountKind.Human, null));
        var otherDevice = new DeviceAuthorizationTransaction
        {
            TenantId = issuer.OtherTenantId, TransactionId = device.Id, ClientId = Client, UserCode = new string('A', 64),
            Scope = ["openid"], UserId = user.UserId, SessionId = Guid.NewGuid(), Status = DeviceAuthorizationStatus.Consumed,
            ExpiresAt = clock.AddMinutes(-1), NextPollAt = clock.AddMinutes(-2), PollIntervalSeconds = 5,
        };
        other.DeviceAuthorizations.Add(otherDevice);
        var unrelated = new TenantToken
        {
            Id = Guid.NewGuid(), TenantId = issuer.OtherTenantId, Subject = user.UserId.ToString(),
            Type = TokenTypeIdentifiers.AccessToken, Status = Statuses.Valid, ExpirationDate = clock.AddMinutes(-1).UtcDateTime,
            ConcurrencyToken = Guid.NewGuid().ToString("N"),
        };
        other.Tokens.Add(unrelated);
        await other.SaveChangesAsync();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            privacy.ExportAsync(request with { TenantId = issuer.OtherTenantId }, null, CancellationToken.None));
        var retained = await privacy.EraseAsync(request, clock.AddDays(-1).UtcDateTime, CancellationToken.None);
        Assert.True(retained.RetainedRecords);
        Assert.Equal(0, retained.TokensRemoved);
        var erased = await privacy.EraseAsync(request, clock.AddHours(2).UtcDateTime, CancellationToken.None);
        Assert.False(erased.RetainedRecords);
        Assert.True(erased.GrantsRemoved > 0);
        Assert.True(erased.TokensRemoved > 1);
        Assert.Empty((await privacy.ExportAsync(request, null, CancellationToken.None)).Records);

        var otherPrivacy = new AuthorizationSubjectData(other, Binding(other, issuer.OtherTenantId));
        var isolated = (await otherPrivacy.ExportAsync(request with { TenantId = issuer.OtherTenantId },
            null, CancellationToken.None)).Records;
        Assert.Contains(isolated, record => record.Kind == "device" && record.Id == otherDevice.TransactionId);
        Assert.Contains(isolated, record => record.Kind == "token" && record.Id == unrelated.Id);
    }

    private static TenantBinding Binding(TenantDbContext database, Guid tenantId)
    {
        var binding = new TenantBinding();
        binding.Bind(tenantId, database.Database.GetConnectionString()!);
        return binding;
    }
}
