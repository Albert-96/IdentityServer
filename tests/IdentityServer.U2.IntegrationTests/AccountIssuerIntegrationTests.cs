using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using IdentityServer.Application.Identity;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using IdentityServer.U1.Fixtures;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.U2.IntegrationTests;

public sealed class AccountIssuerIntegrationTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RestartedWorkerFindsClaimsWithoutReservationsAndLegacyReservationsWithoutClaims(bool legacy)
    {
        await using var issuer = new LocalIssuer();
        var root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"u2-restart-{Guid.NewGuid():N}"));
        try
        {
            var (ledgerRoot, settings) = CreatePrivacySettings(issuer, root);
            await issuer.StartAsync(configuration: settings);
            Assert.Equal(0, await issuer.InitializeErasureLedgerAsync());
            issuer.StopPrimary();
            await using var database = issuer.TenantDatabase();
            var user = await database.Users.AsNoTracking().SingleAsync();
            var owner = new PrivacyOwner(new(issuer.TenantId, user.UserId), Guid.NewGuid());
            var unstarted = owner with { RequestId = Guid.NewGuid() };
            var now = DateTimeOffset.UtcNow.AddMinutes(-5);
            var store = new PrivacyStore(database, AccountStoreTests.Binding(issuer.TenantId));
            Assert.True(await store.TryCreateVerifiedAsync(VerifiedRequest(owner, now), default));
            Assert.True(await store.TryCreateVerifiedAsync(VerifiedRequest(unstarted, now), default));
            await issuer.WithDataProtectionAsync(async provider =>
            {
                var ledger = new ProtectedErasureLedger(ledgerRoot, provider);
                if (legacy)
                {
                    await ledger.ReserveAsync(owner, "fixture", now, default);
                    Assert.Equal(PrivacyRequestStatus.Verified, (await store.ReadRequestAsync(owner, default))!.Status);
                }
                else
                {
                    Assert.NotNull(await store.TryClaimAsync(owner, now, TimeSpan.FromMinutes(2), default));
                    Assert.Empty((await ledger.ReadRecoveryJournalAsync(issuer.TenantId, default)).Pending);
                }

                await issuer.StartReplicaAsync();
                await WaitForCompletionAsync(store, owner);
                var completion = Assert.Single(await ledger.ReadAsync(issuer.TenantId, 0, 1, default));
                Assert.Equal(owner.RequestId, completion.RequestId);
                Assert.Equal(owner.Account.UserId, ledger.ReadSubject(completion));
                Assert.Equal(UserStatus.Disabled, (await database.Users.AsNoTracking().SingleAsync()).Status);
                Assert.Equal(PrivacyRequestStatus.Verified, (await store.ReadRequestAsync(unstarted, default))!.Status);
            });
        }
        finally
        {
            await issuer.DisposeAsync();
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task RestoredIssuerMaintenanceFinishesAnInterruptedErasureBeforeFreshAdmission()
    {
        await using var issuer = new LocalIssuer();
        var root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"u2-restore-worker-{Guid.NewGuid():N}"));
        try
        {
            var (ledgerRoot, settings) = CreatePrivacySettings(issuer, root);
            await issuer.StartAsync(configuration: settings);
            Assert.Equal(0, await issuer.InitializeErasureLedgerAsync());
            var cookies = new CookieContainer();
            using var primary = new IssuerHttp(issuer.BaseUri, cookies);
            const string clientId = "restored-erasure-worker-fixture";
            await AuthorizeAsync(issuer, primary, clientId, await primary.RegisterAsync(issuer, clientId));
            issuer.StopPrimary();

            await using var database = issuer.TenantDatabase();
            var user = await database.Users.AsNoTracking().SingleAsync();
            var owner = new PrivacyOwner(new(issuer.TenantId, user.UserId), Guid.NewGuid());
            var scope = AccountStoreTests.Binding(issuer.TenantId);
            var store = new PrivacyStore(database, scope);
            var authorization = new AuthorizationSubjectData(database, scope);
            await using var other = issuer.TenantDatabase(issuer.OtherTenantId);
            other.Users.Add(new(issuer.OtherTenantId, user.UserId, user.Email, user.UserName, UserStatus.Active, AccountKind.Human, "other-verifier"));
            await other.SaveChangesAsync();
            await issuer.WithDataProtectionAsync(async provider =>
            {
                var clock = TimeProvider.System;
                var ledger = new ProtectedErasureLedger(ledgerRoot, provider);
                var policy = new PrivacyPolicy("fixture", TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(7), TimeSpan.Zero);
                var policies = new PrivacyPolicies(new Dictionary<(Guid, string), PrivacyPolicy> { [(issuer.TenantId, policy.Revision)] = policy },
                    new Dictionary<Guid, string> { [issuer.TenantId] = policy.Revision });
                var restore = new AccountRestore(ledger, new(provider, clock), policies);
                var checkpoint = new RecoveryCheckpoint(issuer.TenantId, "worker-backup", 0, 0);
                var expiration = clock.GetUtcNow().AddMinutes(10);
                var sealedCheckpoint = restore.ProtectCheckpoint(checkpoint, expiration);
                string Evidence(long watermark) => restore.ProtectAuthoritativeEvidence(issuer.TenantId,
                    new(checkpoint.BackupCheckpoint, watermark, 0, []), expiration);
                var originalEvidence = Evidence(0);
                var originalMarker = await restore.ReconcileAsync(issuer.TenantId, checkpoint.BackupCheckpoint, sealedCheckpoint,
                    originalEvidence, store, authorization, clock, expiration, default);
                Assert.NotNull(originalMarker);
                var prefix = $"IdentityServer__Accounts__RestoredTenants__{issuer.TenantId:D}__";
                Dictionary<string, string> RestoredSettings(string evidence, string marker) => new()
                {
                    ["IdentityServer__Accounts__RestoredEnvironment"] = "true",
                    [prefix + "BackupCheckpoint"] = checkpoint.BackupCheckpoint,
                    [prefix + "ProtectedCheckpoint"] = sealedCheckpoint,
                    [prefix + "AuthoritativeEvidence"] = evidence,
                    [prefix + "AdmissionMarker"] = marker,
                };
                var restoredAddress = await issuer.StartReplicaAsync(RestoredSettings(originalEvidence, originalMarker));
                using var initial = new IssuerHttp(restoredAddress, cookies, new Uri(issuer.BaseUri).Authority);
                var csrf = await initial.GetTokenAsync("/api/u2/account");
                const string privacy = "/api/u2/account/privacy";
                using var verified = await initial.PostAsync(privacy, new { owner.RequestId, operation = "erase", confirmed = true }, csrf);
                Assert.Equal(HttpStatusCode.Accepted, verified.StatusCode);
                using var body = await IssuerHttp.ReadJsonAsync(verified);
                var resume = new { issuer.TenantId, capability = body.RootElement.GetProperty("receiptCapability").GetString() };
                var request = (await store.ReadRequestAsync(owner, default))!;
                var cutoff = request.VerifiedAt!.Value;
                var interruptedAt = clock.GetUtcNow().AddMinutes(-5);
                var lease = Assert.IsType<PrivacyLease>(await store.TryClaimAsync(owner, interruptedAt, TimeSpan.FromMinutes(2), default));
                await ledger.ReserveAsync(owner, policy.Revision, cutoff, default);
                Assert.True(await store.TryEraseIdentityAsync(lease, interruptedAt, default));
                using var quarantined = await initial.PostAsync(privacy + "/erasure", resume, csrf);
                Assert.Equal(HttpStatusCode.BadRequest, quarantined.StatusCode);

                Assert.Empty(await restore.InspectInterruptedAsync(issuer.TenantId, checkpoint.BackupCheckpoint, sealedCheckpoint,
                    null, originalMarker, default));
                Assert.Empty(await restore.InspectInterruptedAsync(issuer.TenantId, checkpoint.BackupCheckpoint, sealedCheckpoint,
                    Evidence(1), originalMarker, default));
                Assert.Empty(await restore.InspectInterruptedAsync(issuer.OtherTenantId, checkpoint.BackupCheckpoint, sealedCheckpoint,
                    originalEvidence, originalMarker, default));

                var restartedAddress = await issuer.StartReplicaAsync(RestoredSettings(originalEvidence, originalMarker));
                using var restarted = new IssuerHttp(restartedAddress, cookies, new Uri(issuer.BaseUri).Authority);
                await WaitForCompletionAsync(store, owner);
                using var stale = await restarted.PostAsync(privacy + "/erasure", resume, csrf);
                Assert.Equal(HttpStatusCode.BadRequest, stale.StatusCode);
                Assert.DoesNotContain(await database.Grants.AsNoTracking().ToListAsync(), grant => grant.Status == "valid");
                Assert.Equal("other-verifier", (await other.Users.AsNoTracking().SingleAsync()).CredentialReference);

                var currentEvidence = Evidence(1);
                var currentMarker = await restore.ReconcileAsync(issuer.TenantId, checkpoint.BackupCheckpoint, sealedCheckpoint,
                    currentEvidence, store, authorization, clock, expiration, default);
                Assert.NotNull(currentMarker);
                var admittedAddress = await issuer.StartReplicaAsync(RestoredSettings(currentEvidence, currentMarker));
                using var admitted = new IssuerHttp(admittedAddress, cookies, new Uri(issuer.BaseUri).Authority);
                using var replay = await admitted.PostAsync(privacy + "/erasure", resume, csrf);
                Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
                Assert.Single(await ledger.ReadAsync(issuer.TenantId, 0, 1, default));
            });
        }
        finally
        {
            await issuer.DisposeAsync();
            root.Delete(recursive: true);
        }
    }

    private static (string Ledger, Dictionary<string, string> Settings) CreatePrivacySettings(LocalIssuer issuer, DirectoryInfo root)
    {
        var ledger = root.CreateSubdirectory("ledger").FullName;
        const string accounts = "IdentityServer__Accounts__";
        var approved = $"{accounts}ApprovedPrivacyPolicies__{issuer.TenantId:D}__fixture__";
        return (ledger, new Dictionary<string, string>
        {
            [accounts + "EnablePrivacyOperations"] = "true",
            [accounts + "PrivateArtifactRoot"] = root.CreateSubdirectory("artifacts").FullName,
            [accounts + "ErasureLedgerRoot"] = ledger,
            [$"{accounts}ActivePrivacyPolicies__{issuer.TenantId:D}"] = "fixture",
            [approved + "ExportFileRetention"] = "00:02:00",
            [approved + "ErasureReceiptRetention"] = "00:07:00",
            [approved + "AuthorizationRetention"] = "00:00:00",
        });
    }

    private static PrivacyRequest VerifiedRequest(PrivacyOwner owner, DateTimeOffset now) =>
        new(owner.Account.TenantId, owner.RequestId, owner.Account.UserId, PrivacyOperation.Erase)
        {
            Status = PrivacyRequestStatus.Verified, PolicyRevision = "fixture", VerifiedAt = now,
        };

    private static async Task WaitForCompletionAsync(PrivacyStore store, PrivacyOwner owner)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        while ((await store.ReadRequestAsync(owner, timeout.Token))?.Status != PrivacyRequestStatus.Complete)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(100), timeout.Token);
        }
    }

    [Fact]
    public async Task ErasureRefusesAnUnavailableLedgerWithoutChangingEitherStoreAndCanResumeAfterRecovery()
    {
        await using var issuer = new LocalIssuer();
        var root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"u2-privacy-{Guid.NewGuid():N}"));
        try
        {
            var ledgerRoot = root.CreateSubdirectory("ledger");
            var accounts = "IdentityServer__Accounts__";
            var approved = $"{accounts}ApprovedPrivacyPolicies__{issuer.TenantId:D}__fixture__";
            await issuer.StartAsync(configuration: new Dictionary<string, string>
            {
                [accounts + "EnablePrivacyOperations"] = "true",
                [accounts + "PrivateArtifactRoot"] = root.CreateSubdirectory("artifacts").FullName,
                [accounts + "ErasureLedgerRoot"] = ledgerRoot.FullName,
                [$"{accounts}ActivePrivacyPolicies__{issuer.TenantId:D}"] = "fixture",
                [approved + "ExportFileRetention"] = "00:02:00",
                [approved + "ErasureReceiptRetention"] = "00:07:00",
                [approved + "AuthorizationRetention"] = "00:00:00",
            });
            using var browser = new IssuerHttp(issuer.BaseUri);
            const string clientId = "privacy-ledger-fixture";
            var secret = await browser.RegisterAsync(issuer, clientId);
            await AuthorizeAsync(issuer, browser, clientId, secret);
            var csrf = await browser.GetTokenAsync("/api/u2/account");
            const string privacy = "/api/u2/account/privacy";
            var input = new { requestId = Guid.NewGuid(), operation = "erase", confirmed = true };
            await using var database = issuer.TenantDatabase();
            var subject = await database.Users.AsNoTracking().SingleAsync();
            var grants = await database.Grants.AsNoTracking().OrderBy(grant => grant.Id)
                .Select(grant => new { grant.Id, grant.Status, grant.ConcurrencyToken }).ToArrayAsync();
            var tokens = await database.Tokens.AsNoTracking().OrderBy(token => token.Id)
                .Select(token => new { token.Id, token.Status, token.ConcurrencyToken }).ToArrayAsync();
            Assert.NotEmpty(grants);
            Assert.NotEmpty(tokens);

            using var admissionDenied = await browser.PostAsync(privacy, input, csrf);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, admissionDenied.StatusCode);
            Assert.Empty(await database.PrivacyRequests.ToListAsync());
            await AssertStoresUnchangedAsync();

            var provisioned = await issuer.InitializeErasureLedgerAsync();
            Assert.True(provisioned == 0, issuer.Diagnostics);
            using var verified = await browser.PostAsync(privacy, input, csrf);
            Assert.Equal(HttpStatusCode.Accepted, verified.StatusCode);
            using var request = await IssuerHttp.ReadJsonAsync(verified);
            var capability = request.RootElement.GetProperty("receiptCapability").GetString();
            var resume = new { issuer.TenantId, capability };

            var ledger = Path.Combine(ledgerRoot.FullName, issuer.TenantId.ToString("N"), "erasure-ledger");
            var original = await File.ReadAllBytesAsync(ledger);
            File.Delete(ledger);
            using var missing = await browser.PostAsync(privacy + "/erasure", resume, csrf);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, missing.StatusCode);
            await AssertStoresUnchangedAsync();
            Assert.NotEqual(0, await issuer.InitializeErasureLedgerAsync());
            Assert.False(File.Exists(ledger));

            await File.WriteAllBytesAsync(ledger, "invalid fixture ledger"u8.ToArray());
            using var corrupt = await browser.PostAsync(privacy + "/erasure", resume, csrf);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, corrupt.StatusCode);
            await AssertStoresUnchangedAsync();

            await File.WriteAllBytesAsync(ledger, original);
            using var finished = await browser.PostAsync(privacy + "/erasure", resume, csrf);
            Assert.Equal(HttpStatusCode.OK, finished.StatusCode);
            var erased = await database.Users.AsNoTracking().SingleAsync();
            Assert.Equal(UserStatus.Disabled, erased.Status);
            using var repeated = await browser.PostAsync(privacy + "/erasure", resume, csrf);
            Assert.Equal(HttpStatusCode.OK, repeated.StatusCode);
            Assert.Equal(erased.CredentialVersion, (await database.Users.AsNoTracking().SingleAsync()).CredentialVersion);
            Assert.Equal(PrivacyRequestStatus.Complete, (await database.PrivacyRequests.AsNoTracking().SingleAsync()).Status);

            async Task AssertStoresUnchangedAsync()
            {
                var unchanged = await database.Users.AsNoTracking().SingleAsync();
                Assert.Equal(subject.CredentialReference, unchanged.CredentialReference);
                Assert.Equal(subject.Status, unchanged.Status);
                Assert.Equal(subject.Email, unchanged.Email);
                Assert.Equal(grants, await database.Grants.AsNoTracking().OrderBy(grant => grant.Id)
                    .Select(grant => new { grant.Id, grant.Status, grant.ConcurrencyToken }).ToArrayAsync());
                Assert.Equal(tokens, await database.Tokens.AsNoTracking().OrderBy(token => token.Id)
                    .Select(token => new { token.Id, token.Status, token.ConcurrencyToken }).ToArrayAsync());
            }
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task ASecondReplicaReconcilesLostResetCompletionWithOneCredentialWrite()
    {
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync(configuration: AccountConfiguration());
        var secondOrigin = await issuer.StartReplicaAsync();
        var cookies = new CookieContainer();
        using var first = new IssuerHttp(issuer.BaseUri, cookies);
        using var replica = new IssuerHttp(secondOrigin, cookies, new Uri(issuer.BaseUri).Authority);
        await first.RegisterAsync(issuer, "account-reset-fixture");
        var csrf = await first.GetTokenAsync("/api/u2/account");
        await using var database = issuer.TenantDatabase();
        var subject = await database.Users.AsNoTracking().SingleAsync();
        var action = await issuer.SeedActionAsync(issuer.TenantId, subject.UserId, AccountProofPurpose.ResetPassword,
            (protector, _, expiry) => protector.Seal(issuer.TenantId, AccountProofPurpose.ResetPassword.ToString(),
                new { Email = subject.Email }, expiry));

        using var verify = await first.PostAsync("/api/u2/account/recovery/verify", action, csrf);
        using var capabilityJson = await IssuerHttp.ReadJsonAsync(verify);
        var capability = capabilityJson.RootElement.GetProperty("capability").GetString()!;
        using var pending = await replica.PostAsync("/api/u2/account/recovery/status", new { issuer.TenantId, capability }, csrf);
        using var pendingJson = await IssuerHttp.ReadJsonAsync(pending);
        Assert.Equal("pending", pendingJson.RootElement.GetProperty("stage").GetString());
        using var misplaced = await replica.PostAsync("/api/u2/account/recovery/status",
            new { tenantId = issuer.OtherTenantId, capability }, csrf);
        Assert.Equal(HttpStatusCode.BadRequest, misplaced.StatusCode);

        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        // Discard the first response body to model a client that lost its completion acknowledgement.
        using (await first.PostAsync("/api/u2/account/recovery/complete", new { action, capability, password }, csrf))
        {
        }

        using var reconciled = await replica.PostAsync("/api/u2/account/recovery/status", new { issuer.TenantId, capability }, csrf);
        using var completed = await IssuerHttp.ReadJsonAsync(reconciled);
        Assert.Equal("complete", completed.RootElement.GetProperty("stage").GetString());
        using var duplicate = await replica.PostAsync("/api/u2/account/recovery/complete", new { action, capability, password }, csrf);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        var changed = await database.Users.AsNoTracking().SingleAsync();
        Assert.Equal(1, changed.CredentialVersion);
        Assert.Equal(PasswordVerificationResult.Success,
            new PasswordHasher<TenantUser>().VerifyHashedPassword(changed, changed.CredentialReference!, password));
        Assert.Equal(RecoveryOperationStatus.Complete, (await database.RecoveryOperations.AsNoTracking().SingleAsync()).Status);
        using var retired = await replica.GetAsync("/api/u2/account");
        using var retiredView = await IssuerHttp.ReadJsonAsync(retired);
        Assert.False(retiredView.RootElement.GetProperty("signedIn").GetBoolean());
    }

    [Fact]
    public async Task ResetVerificationRequiresCsrfAndAnEnabledCredentialWriter()
    {
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync();
        using var client = new IssuerHttp(issuer.BaseUri);
        var csrf = await client.GetTokenAsync("/api/u2/account");
        var action = new AccountActionProof(issuer.TenantId, Guid.NewGuid(), Guid.NewGuid(), "invalid-fixture-proof");
        using var unknown = await client.PostAsync("/api/u2/account/recovery", new { issuer.TenantId, email = issuer.Email }, csrf);
        Assert.Equal(HttpStatusCode.Accepted, unknown.StatusCode);
        using var noCsrf = await client.PostAsync("/api/u2/account/recovery/verify", action, null);
        using var gated = await client.PostAsync("/api/u2/account/recovery/verify", action, csrf);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, gated.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RelyingPartyLogoutUsesDiscoveryConfirmationAndItsExactRegisteredCallback(bool useForm)
    {
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync();
        using var administrator = new IssuerHttp(issuer.BaseUri);
        using var browser = new IssuerHttp(issuer.BaseUri);
        const string clientId = "logout-protocol-fixture";
        var logout = issuer.ClientUri + "signed-out";
        var secret = await administrator.RegisterAsync(issuer, clientId, logout);

        using var discovery = await browser.GetAsync("/.well-known/openid-configuration");
        using var metadata = await IssuerHttp.ReadJsonAsync(discovery);
        Assert.Equal(issuer.BaseUri + "connect/logout", metadata.RootElement.GetProperty("end_session_endpoint").GetString());
        var idToken = await AuthorizeAsync(issuer, browser, clientId, secret);
        var protocol = new Dictionary<string, string>
        {
            ["client_id"] = clientId, ["id_token_hint"] = idToken,
            ["post_logout_redirect_uri"] = logout, ["state"] = "fixture-rp-state",
        };

        using var provisional = useForm ? await browser.PostFormAsync("/connect/logout", protocol) :
            await browser.GetAsync(QueryHelpers.AddQueryString("/connect/logout", protocol.Select(
                pair => new KeyValuePair<string, string?>(pair.Key, pair.Value))));
        using var page = useForm ? await browser.GetAsync(provisional.Headers.Location!.OriginalString) : null;
        var form = await (page ?? provisional).Content.ReadAsStringAsync();
        (page ?? provisional).EnsureSuccessStatusCode();
        Assert.Contains("Confirm sign out", form);
        Assert.DoesNotContain(idToken, form);

        using var bypass = await browser.PostFormAsync("/connect/logout", new Dictionary<string, string>
        {
            ["confirmation"] = HiddenValue(form, "confirmation"),
        });
        Assert.Equal(HttpStatusCode.BadRequest, bypass.StatusCode);

        using var ended = await browser.PostFormAsync("/connect/logout", new Dictionary<string, string>
        {
            ["confirmation"] = HiddenValue(form, "confirmation"),
            ["__RequestVerificationToken"] = HiddenValue(form, "__RequestVerificationToken"),
        });
        Assert.Equal(HttpStatusCode.Redirect, ended.StatusCode);
        Assert.Equal(logout, ended.Headers.Location!.GetLeftPart(UriPartial.Path));
        Assert.Equal("fixture-rp-state", QueryHelpers.ParseQuery(ended.Headers.Location.Query)["state"].ToString());

        using var account = await browser.GetAsync("/api/u2/account");
        using var view = await IssuerHttp.ReadJsonAsync(account);
        Assert.False(view.RootElement.GetProperty("signedIn").GetBoolean());
    }

    private static async Task<string> AuthorizeAsync(LocalIssuer issuer, IssuerHttp browser, string clientId, string secret)
    {
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var authorize = QueryHelpers.AddQueryString("/connect/authorize", new Dictionary<string, string?>
        {
            ["response_type"] = "code", ["client_id"] = clientId, ["redirect_uri"] = issuer.Callback,
            ["scope"] = $"openid {issuer.Scope}", ["code_challenge"] = AccountFederation.CodeChallenge(verifier),
            ["code_challenge_method"] = "S256", ["tenant_hint"] = issuer.Organization,
        });
        using var started = await browser.GetAsync(authorize);
        var flow = QueryHelpers.ParseQuery(started.Headers.Location!.OriginalString.Split('?')[1])["flow"];
        var url = $"/api/u1/signin/{flow}";
        using var login = await browser.PostAsync(url + "/credentials", new { email = issuer.Email, password = issuer.Password },
            await browser.GetTokenAsync(url));
        login.EnsureSuccessStatusCode();
        using var consent = await browser.PostAsync(url + "/consent", new { approved = true }, await browser.GetTokenAsync(url));
        using var result = await IssuerHttp.ReadJsonAsync(consent);
        using var callback = await browser.GetAsync(result.RootElement.GetProperty("next").GetString()!);
        using var tokens = await browser.PostFormAsync("/connect/token", new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code", ["client_id"] = clientId, ["client_secret"] = secret,
            ["code"] = QueryHelpers.ParseQuery(callback.Headers.Location!.Query)["code"].ToString(),
            ["code_verifier"] = verifier, ["redirect_uri"] = issuer.Callback,
        });
        using var payload = await IssuerHttp.ReadJsonAsync(tokens);
        return payload.RootElement.GetProperty("id_token").GetString()!;
    }

    private static string HiddenValue(string form, string name)
    {
        var field = Regex.Match(form, $"name=\"{Regex.Escape(name)}\" value=\"([^\"]+)\"");
        Assert.True(field.Success);
        return WebUtility.HtmlDecode(field.Groups[1].Value);
    }

    internal static IReadOnlyDictionary<string, string> AccountConfiguration() => new Dictionary<string, string>
    {
        ["IdentityServer__Accounts__EnableCredentialWrites"] = "true",
        ["IdentityServer__Accounts__CredentialVersionReadersReady"] = "true",
        ["IdentityServer__Accounts__BreachedPasswordDigests__0"] =
            Convert.ToHexString(SHA256.HashData("fixture leaked password"u8)),
    };
}
