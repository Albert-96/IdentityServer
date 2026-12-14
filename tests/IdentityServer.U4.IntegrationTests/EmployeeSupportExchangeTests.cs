using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using IdentityServer.Domain.AdminPermissions;
using IdentityServer.Domain.ClientRegistry;
using IdentityServer.Domain.Identity;
using IdentityServer.Infrastructure.Persistence;
using IdentityServer.U1.Fixtures;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace IdentityServer.U4.IntegrationTests;

public sealed class EmployeeSupportExchangeTests
{
    private const string Portal = "employee-portal";
    private const string SupportAudience = "urn:identityserver:internal:tenant-operations";
    private const string SupportScope = "employee-support";

    [Fact]
    public async Task TenantApiRequiresManagementScopeAndLooksUpRecordsOnlyInTheTokenTenant()
    {
        await using var issuer = new LocalIssuer();
        var providerId = Guid.NewGuid();
        const string authority = "https://configured-provider.example.test";
        var approved = $"IdentityServer__Accounts__ApprovedProviders__{issuer.TenantId:D}__{providerId:D}__";
        await issuer.StartAsync(configuration: new Dictionary<string, string>
        {
            ["IdentityServer__TenantManagementAudience"] = issuer.Audience,
            ["IdentityServer__Accounts__EnableCredentialWrites"] = "true",
            ["IdentityServer__Accounts__CredentialVersionReadersReady"] = "true",
            ["IdentityServer__Accounts__BreachedPasswordDigests__0"] = new string('0', 64),
            [approved + "Issuer"] = authority,
            [approved + "Destinations__0"] = authority + "/.well-known/openid-configuration",
        });
        using var browser = new IssuerHttp(issuer.BaseUri);
        var secret = await browser.RegisterAsync(issuer, Portal);
        Guid tenantUser;
        Guid allowedScopeId;
        var mutationTarget = Guid.NewGuid();
        var otherUser = Guid.NewGuid();
        await using (var db = issuer.TenantDatabase())
        {
            var admin = await db.Users.SingleAsync();
            tenantUser = admin.UserId;
            db.Users.Add(new(issuer.TenantId, mutationTarget, "managed@example.test", "MANAGED", UserStatus.Active,
                AccountKind.Human, null));
            var grant = await db.AdminRoleGrants.SingleAsync();
            db.Entry(grant).Property(value => value.Permissions).CurrentValue =
                [.. grant.Permissions, AdminRoleGrant.ManageAccounts, AdminRoleGrant.ManageProviders, AdminRoleGrant.ManageConsents];
            var client = await db.Applications.SingleAsync(value => value.ClientId == Portal);
            var permissions = JsonSerializer.Deserialize<string[]>(client.Permissions!)!;
            client.Permissions = JsonSerializer.Serialize(permissions.Append(Permissions.Prefixes.Scope + "tenant-admin"));
            var resourceId = await db.ApiResources.Where(resource => resource.Name == issuer.Audience)
                .Select(resource => resource.ResourceId).SingleAsync();
            allowedScopeId = await db.Scopes.Where(scope => scope.Name == issuer.Scope).Select(scope => scope.Id).SingleAsync();
            db.Scopes.Add(new TenantScope { Id = Guid.NewGuid(), TenantId = issuer.TenantId, ResourceId = resourceId, Name = "tenant-admin",
                Resources = JsonSerializer.Serialize(new[] { issuer.Audience }) });
            await db.SaveChangesAsync();
        }

        await using (var db = issuer.TenantDatabase(issuer.OtherTenantId))
        {
            db.Users.Add(new(issuer.OtherTenantId, otherUser, "other@example.test", "OTHER", UserStatus.Active, AccountKind.Human, null));
            await db.SaveChangesAsync();
        }

        var withoutScope = await SignInAsync(issuer, secret);
        var withScope = await SignInAsync(issuer, secret, "tenant-admin");
        using var http = new HttpClient { BaseAddress = new Uri(issuer.BaseUri) };
        using var anonymous = await http.GetAsync($"/api/v1/users/{tenantUser:D}");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        using var denied = await ReadUserAsync(http, tenantUser, withoutScope);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var accepted = await ReadUserAsync(http, tenantUser, withScope);
        Assert.True(accepted.IsSuccessStatusCode, (await accepted.Content.ReadAsStringAsync()) + issuer.Diagnostics);
        Assert.NotNull(accepted.Headers.ETag);
        using var crossTenant = await ReadUserAsync(http, otherUser, withScope);
        Assert.Equal(HttpStatusCode.NotFound, crossTenant.StatusCode);

        using var firstPageResponse = await ReadPageAsync(http, "/api/v1/users?limit=1", withScope);
        Assert.True(firstPageResponse.IsSuccessStatusCode, await firstPageResponse.Content.ReadAsStringAsync());
        using var firstPage = await IssuerHttp.ReadJsonAsync(firstPageResponse);
        var firstId = Assert.Single(firstPage.RootElement.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        var cursor = Uri.EscapeDataString(firstPage.RootElement.GetProperty("nextCursor").GetString()!);
        using var secondPageResponse = await ReadPageAsync(http, $"/api/v1/users?limit=1&cursor={cursor}", withScope);
        Assert.True(secondPageResponse.IsSuccessStatusCode, await secondPageResponse.Content.ReadAsStringAsync());
        using var secondPage = await IssuerHttp.ReadJsonAsync(secondPageResponse);
        var secondId = Assert.Single(secondPage.RootElement.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();
        Assert.NotEqual(firstId, secondId);
        Assert.Contains(firstId, new[] { tenantUser, mutationTarget });
        Assert.Contains(secondId, new[] { tenantUser, mutationTarget });
        Assert.False(secondPage.RootElement.TryGetProperty("nextCursor", out _));
        using var wrongCollection = await ReadPageAsync(http, $"/api/v1/clients?limit=1&cursor={cursor}", withScope);
        Assert.Equal(HttpStatusCode.BadRequest, wrongCollection.StatusCode);

        using var target = await ReadUserAsync(http, mutationTarget, withScope);
        var previous = target.Headers.ETag!.ToString();
        var operation = Guid.NewGuid().ToString("N");
        using var missing = await DisableAsync(http, mutationTarget, withScope, operation, null);
        Assert.Equal((HttpStatusCode)428, missing.StatusCode);
        using var disabled = await DisableAsync(http, mutationTarget, withScope, operation, previous);
        Assert.True(disabled.IsSuccessStatusCode, await disabled.Content.ReadAsStringAsync());
        var after = disabled.Headers.ETag!.ToString();
        Assert.NotEqual(previous, after);
        using var replay = await DisableAsync(http, mutationTarget, withScope, operation, previous);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(after, replay.Headers.ETag!.ToString());
        Assert.Equal(await disabled.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        using var conflict = await DisableAsync(http, mutationTarget, withScope, operation, after);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        using var stale = await DisableAsync(http, mutationTarget, withScope, Guid.NewGuid().ToString("N"), previous);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);

        var path = $"/api/v1/users/{mutationTarget:D}";
        using var changedName = await SendCatalogAsync(http, withScope, HttpMethod.Put, path,
            new { displayName = "Managed User" }, after);
        Assert.True(changedName.IsSuccessStatusCode, await changedName.Content.ReadAsStringAsync());
        using var changedNameJson = await IssuerHttp.ReadJsonAsync(changedName);
        Assert.Equal("Managed User", changedNameJson.RootElement.GetProperty("displayName").GetString());
        using var missingVerification = await SendCatalogAsync(http, withScope, HttpMethod.Delete, path,
            version: changedName.Headers.ETag!.ToString());
        Assert.Equal(HttpStatusCode.Conflict, missingVerification.StatusCode);

        var invitationKey = Guid.NewGuid().ToString("N");
        var invitationInput = new { email = "c02-invited@example.test", displayName = "Invited User" };
        using var invitation = await SendCatalogAsync(http, withScope, HttpMethod.Post, "/api/v1/users", invitationInput, key: invitationKey);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, invitation.StatusCode);
        using var invitationRetry = await SendCatalogAsync(http, withScope, HttpMethod.Post, "/api/v1/users", invitationInput, key: invitationKey);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, invitationRetry.StatusCode);
        using var invitationConflict = await SendCatalogAsync(http, withScope, HttpMethod.Post, "/api/v1/users",
            invitationInput with { displayName = "New Name" }, key: invitationKey);
        Assert.Equal(HttpStatusCode.Conflict, invitationConflict.StatusCode);
        await using (var database = issuer.TenantDatabase())
        {
            var createdUser = await database.Users.SingleAsync(user => user.Email == invitationInput.email);
            Assert.Equal(invitationInput.displayName, createdUser.DisplayName);
            Assert.Single(await database.Invitations.Where(row => row.PendingUserId == createdUser.UserId).ToArrayAsync());
        }

        const string newClient = "u4-managed-spa";
        var registration = new
        {
            clientId = newClient, clientType = "public", displayName = "Managed browser client",
            redirectUris = new[] { issuer.Callback }, postLogoutRedirectUris = Array.Empty<string>(),
            allowedGrants = new[] { GrantTypes.AuthorizationCode }, allowedScopeIds = new[] { allowedScopeId },
            firstParty = false, tokenEndpointAuthMethod = "none", enabledFeatures = Array.Empty<string>(),
        };
        var clientOperation = Guid.NewGuid().ToString("N");
        using var clientCreated = await CreateClientAsync(http, withScope, clientOperation, registration);
        Assert.True(clientCreated.StatusCode == HttpStatusCode.Created, await clientCreated.Content.ReadAsStringAsync());
        using var clientReplay = await CreateClientAsync(http, withScope, clientOperation, registration);
        Assert.Equal(HttpStatusCode.Created, clientReplay.StatusCode);
        Assert.Equal(clientCreated.Headers.ETag!.ToString(), clientReplay.Headers.ETag!.ToString());
        Assert.Equal(await clientCreated.Content.ReadAsStringAsync(), await clientReplay.Content.ReadAsStringAsync());
        var clientVersion = clientCreated.Headers.ETag!.ToString();
        var update = new
        {
            registration.clientType, displayName = "Updated browser client", registration.redirectUris,
            registration.postLogoutRedirectUris, registration.allowedGrants, registration.allowedScopeIds,
            registration.firstParty, registration.tokenEndpointAuthMethod, registration.enabledFeatures,
        };
        using var changed = await EditClientAsync(http, withScope, HttpMethod.Put, newClient, clientVersion, update);
        Assert.True(changed.IsSuccessStatusCode, await changed.Content.ReadAsStringAsync());
        Assert.NotEqual(clientVersion, changed.Headers.ETag!.ToString());
        using var staleDelete = await EditClientAsync(http, withScope, HttpMethod.Delete, newClient, clientVersion, null);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleDelete.StatusCode);
        using var deleted = await EditClientAsync(http, withScope, HttpMethod.Delete, newClient, changed.Headers.ETag!.ToString(), null);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        await TestScopeAndResourceLifecycleAsync(http, withScope);
        await TestProviderLifecycleAsync(http, withScope, authority, providerId);
        await TestConsentRevocationAsync(http, withScope);
    }

    private static async Task TestConsentRevocationAsync(HttpClient http, string token)
    {
        const string collection = "/api/v1/consents";
        using var listed = await SendCatalogAsync(http, token, HttpMethod.Get, collection);
        Assert.True(listed.IsSuccessStatusCode, await listed.Content.ReadAsStringAsync());
        using var payload = await IssuerHttp.ReadJsonAsync(listed);
        var consent = Assert.Single(payload.RootElement.GetProperty("items").EnumerateArray()
            .Where(row => row.GetProperty("scopeIds").GetArrayLength() == 1));
        var path = $"{collection}/{consent.GetProperty("id").GetGuid():D}";
        using var current = await SendCatalogAsync(http, token, HttpMethod.Get, path);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        using var missing = await SendCatalogAsync(http, token, HttpMethod.Delete, path);
        Assert.Equal((HttpStatusCode)428, missing.StatusCode);
        using var revoked = await SendCatalogAsync(http, token, HttpMethod.Delete, path, version: current.Headers.ETag!.ToString());
        Assert.True(revoked.StatusCode == HttpStatusCode.NoContent, await revoked.Content.ReadAsStringAsync());
        using var absent = await SendCatalogAsync(http, token, HttpMethod.Get, path);
        Assert.Equal(HttpStatusCode.NotFound, absent.StatusCode);
    }

    private static async Task TestScopeAndResourceLifecycleAsync(HttpClient http, string token)
    {
        const string resources = "/api/v1/resources";
        const string scopes = "/api/v1/scopes";
        var resource = new { name = "Example resource", audience = "urn:local:resource", tokenFormat = "jwt" };
        var resourceKey = Guid.NewGuid().ToString("N");
        using var created = await SendCatalogAsync(http, token, HttpMethod.Post, resources, resource, key: resourceKey);
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var resourceLocation = created.Headers.Location!.OriginalString;
        var resourceTag = created.Headers.ETag!.ToString();
        using var replay = await SendCatalogAsync(http, token, HttpMethod.Post, resources, resource, key: resourceKey);
        Assert.Equal(created.Headers.Location, replay.Headers.Location);
        Assert.Equal(await created.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        using var conflict = await SendCatalogAsync(http, token, HttpMethod.Post, resources,
            resource with { name = "Different request" }, key: resourceKey);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        using var payload = await IssuerHttp.ReadJsonAsync(created);
        var resourceId = payload.RootElement.GetProperty("id").GetGuid();
        Assert.Equal(resource.name, payload.RootElement.GetProperty("name").GetString());
        Assert.Equal(resource.audience, payload.RootElement.GetProperty("audience").GetString());

        var scope = new { name = "local.read", claimNames = Array.Empty<string>(), resourceId, consentPolicy = "required" };
        using var missingResource = await SendCatalogAsync(http, token, HttpMethod.Post, scopes,
            scope with { resourceId = Guid.NewGuid() }, key: Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, missingResource.StatusCode);
        using var reservedScope = await SendCatalogAsync(http, token, HttpMethod.Post, scopes,
            scope with { name = "tenant-admin" }, key: Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, reservedScope.StatusCode);
        using var registered = await SendCatalogAsync(http, token, HttpMethod.Post, scopes, scope, key: Guid.NewGuid().ToString("N"));
        Assert.True(registered.StatusCode == HttpStatusCode.Created, await registered.Content.ReadAsStringAsync());
        var scopeLocation = registered.Headers.Location!.OriginalString;
        using var readScope = await SendCatalogAsync(http, token, HttpMethod.Get, scopeLocation);
        Assert.Equal(HttpStatusCode.OK, readScope.StatusCode);
        using var readScopeJson = await IssuerHttp.ReadJsonAsync(readScope);
        Assert.Equal("required", readScopeJson.RootElement.GetProperty("consentPolicy").GetString());

        using var inUse = await SendCatalogAsync(http, token, HttpMethod.Delete, resourceLocation, version: resourceTag);
        Assert.Equal(HttpStatusCode.Conflict, inUse.StatusCode);
        using var changed = await SendCatalogAsync(http, token, HttpMethod.Put, scopeLocation,
            scope with { consentPolicy = "skip_when_tenant_policy_allows" }, registered.Headers.ETag!.ToString());
        Assert.True(changed.IsSuccessStatusCode, await changed.Content.ReadAsStringAsync());
        using var stale = await SendCatalogAsync(http, token, HttpMethod.Delete, scopeLocation, version: registered.Headers.ETag!.ToString());
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        using var deletedScope = await SendCatalogAsync(http, token, HttpMethod.Delete, scopeLocation, version: changed.Headers.ETag!.ToString());
        Assert.Equal(HttpStatusCode.NoContent, deletedScope.StatusCode);
        using var deletedResource = await SendCatalogAsync(http, token, HttpMethod.Delete, resourceLocation, version: resourceTag);
        Assert.Equal(HttpStatusCode.NoContent, deletedResource.StatusCode);
    }

    private static async Task TestProviderLifecycleAsync(HttpClient http, string token, string authority, Guid providerId)
    {
        const string providers = "/api/v1/identity-providers";
        var provider = new { displayName = "Configured provider", issuer = authority, clientId = "external-client", enabled = true };
        using var denied = await SendCatalogAsync(http, token, HttpMethod.Post, providers,
            provider with { issuer = "https://unapproved.example.test" }, key: Guid.NewGuid().ToString("N"));
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
        using var created = await SendCatalogAsync(http, token, HttpMethod.Post, providers, provider, key: Guid.NewGuid().ToString("N"));
        Assert.True(created.StatusCode == HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var location = created.Headers.Location!.OriginalString;
        Assert.Equal($"{providers}/{providerId:D}", location);
        using var changed = await SendCatalogAsync(http, token, HttpMethod.Put, location,
            provider with { enabled = false }, created.Headers.ETag!.ToString());
        Assert.True(changed.IsSuccessStatusCode, await changed.Content.ReadAsStringAsync());
        using var disabled = await IssuerHttp.ReadJsonAsync(changed);
        Assert.False(disabled.RootElement.GetProperty("enabled").GetBoolean());
        using var removed = await SendCatalogAsync(http, token, HttpMethod.Delete, location, version: changed.Headers.ETag!.ToString());
        Assert.Equal(HttpStatusCode.NoContent, removed.StatusCode);
        using var missing = await SendCatalogAsync(http, token, HttpMethod.Get, location);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    private static async Task<HttpResponseMessage> SendCatalogAsync(HttpClient http, string token, HttpMethod method, string path,
        object? body = null, string? version = null, string? key = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (version is not null) request.Headers.IfMatch.ParseAdd(version);
        if (key is not null) request.Headers.Add("Idempotency-Key", key);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await http.SendAsync(request);
    }

    [Fact]
    public async Task EmployeeExchangeCreatesAnAttributedInvitationForTheExactTarget()
    {
        await using var issuer = new LocalIssuer();
        await issuer.StartAsync(configuration: new Dictionary<string, string>
        {
            ["IdentityServer__ProductTenantId"] = issuer.TenantId.ToString("D"),
            ["IdentityServer__EmployeePortalClientId"] = Portal,
            ["IdentityServer__EmployeePortalAudience"] = issuer.Audience,
        });
        using var browser = new IssuerHttp(issuer.BaseUri);
        var clientSecret = await browser.RegisterAsync(issuer, Portal);
        var employee = await ConfigurePortalAsync(issuer);
        var localSupport = Guid.NewGuid();
        await using (var tenant = issuer.TenantDatabase(issuer.OtherTenantId))
        {
            tenant.Users.Add(new TenantUser(issuer.OtherTenantId, localSupport, "support@internal.invalid", "SUPPORT",
                UserStatus.Active, AccountKind.PlatformSupport, null));
            await tenant.SaveChangesAsync();
        }

        var sourceToken = await SignInAsync(issuer, clientSecret);
        using var http = new HttpClient { BaseAddress = new Uri(issuer.BaseUri) };
        using var supportResponse = await ExchangeAsync(http, issuer, sourceToken, clientSecret);
        Assert.True(supportResponse.IsSuccessStatusCode, (await supportResponse.Content.ReadAsStringAsync()) + issuer.Diagnostics);
        using var supportPayload = await IssuerHttp.ReadJsonAsync(supportResponse);
        var support = supportPayload.RootElement.GetProperty("access_token").GetString()!;
        Assert.False(supportPayload.RootElement.TryGetProperty("refresh_token", out _));
        var jwt = new JsonWebToken(support);
        Assert.Equal(localSupport.ToString("D"), jwt.Subject);
        Assert.Equal(issuer.OtherTenantId.ToString("D"), jwt.GetClaim("tenant_id").Value);
        Assert.Equal(SupportAudience, Assert.Single(jwt.Audiences));
        Assert.Equal(TimeSpan.FromMinutes(10), jwt.ValidTo - jwt.IssuedAt);
        using var actor = JsonDocument.Parse(jwt.GetClaim("act").Value);
        Assert.Equal(employee.ToString("D"), actor.RootElement.GetProperty("sub").GetString());

        using var wrongTenant = await InviteAsync(http, issuer.TenantId, support, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, wrongTenant.StatusCode);
        using var wrongKind = await InviteAsync(http, issuer.OtherTenantId, sourceToken, Guid.NewGuid());
        Assert.Equal(HttpStatusCode.Forbidden, wrongKind.StatusCode);
        var invitation = Guid.NewGuid();
        using var created = await InviteAsync(http, issuer.OtherTenantId, support, invitation);
        Assert.Equal(HttpStatusCode.Accepted, created.StatusCode);
        await using (var tenant = issuer.TenantDatabase(issuer.OtherTenantId))
        {
            var row = await tenant.Invitations.AsNoTracking().SingleAsync(value => value.InvitationId == invitation);
            Assert.Equal(localSupport, row.CreatedByUserId);
            var audit = await tenant.AdministrativeAudit.AsNoTracking().SingleAsync();
            Assert.Contains(employee.ToString("D"), audit.SafePayload, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("invited@example.test", audit.SafePayload, StringComparison.OrdinalIgnoreCase);
        }

        await using (var product = issuer.TenantDatabase())
        {
            await product.AdminRoleGrants.Where(grant => grant.PrincipalId == employee &&
                grant.Role == AdminRoleGrant.PlatformAdmin).ExecuteDeleteAsync();
        }
        using var denied = await ExchangeAsync(http, issuer, sourceToken, clientSecret);
        Assert.Equal(HttpStatusCode.BadRequest, denied.StatusCode);
    }

    private static async Task<Guid> ConfigurePortalAsync(LocalIssuer issuer)
    {
        await using var db = issuer.TenantDatabase();
        var employee = await db.Users.SingleAsync(user => user.Email == issuer.Email);
        db.AdminRoleGrants.Add(new(Guid.NewGuid(), employee.UserId, issuer.TenantId, AdminRoleGrant.PlatformAdmin, []));
        var resource = new ApiResource(Guid.NewGuid(), issuer.TenantId, SupportAudience, "signed");
        db.ApiResources.Add(resource);
        db.Scopes.Add(new TenantScope
        {
            Id = Guid.NewGuid(), TenantId = issuer.TenantId, ResourceId = resource.ResourceId, Name = SupportScope,
            Resources = JsonSerializer.Serialize(new[] { SupportAudience }),
        });
        var portal = await db.Applications.SingleAsync(client => client.ClientId == Portal);
        portal.FirstParty = true;
        var permissions = JsonSerializer.Deserialize<string[]>(portal.Permissions!)!;
        portal.Permissions = JsonSerializer.Serialize(permissions.Concat(new[]
        {
            Permissions.Prefixes.GrantType + GrantTypes.TokenExchange,
            Permissions.Prefixes.Scope + SupportScope,
            Permissions.Prefixes.Audience + SupportAudience,
        }));
        await db.SaveChangesAsync();
        return employee.UserId;
    }

    private static async Task<string> SignInAsync(LocalIssuer issuer, string clientSecret, string? extraScope = null)
    {
        using var browser = new IssuerHttp(issuer.BaseUri);
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        var query = new Dictionary<string, string?>
        {
            ["response_type"] = "code", ["client_id"] = Portal, ["redirect_uri"] = issuer.Callback,
            ["scope"] = extraScope is null ? $"openid {issuer.Scope}" : $"openid {issuer.Scope} {extraScope}",
            ["tenant_hint"] = issuer.Organization,
            ["code_challenge"] = challenge, ["code_challenge_method"] = "S256",
        };
        using var begin = await browser.GetAsync(QueryHelpers.AddQueryString("/connect/authorize", query));
        Assert.Equal(HttpStatusCode.Redirect, begin.StatusCode);
        var flow = QueryHelpers.ParseQuery(begin.Headers.Location!.OriginalString.Split('?')[1])["flow"];
        var path = $"/api/u1/signin/{flow}";
        using var credentials = await browser.PostAsync(path + "/credentials",
            new { email = issuer.Email, password = issuer.Password }, await browser.GetTokenAsync(path));
        credentials.EnsureSuccessStatusCode();
        using var consent = await browser.PostAsync(path + "/consent", new { approved = true }, await browser.GetTokenAsync(path));
        using var result = await IssuerHttp.ReadJsonAsync(consent);
        using var callback = await browser.GetAsync(result.RootElement.GetProperty("next").GetString()!);
        Assert.Equal(HttpStatusCode.Redirect, callback.StatusCode);
        var code = QueryHelpers.ParseQuery(callback.Headers.Location!.Query)["code"].ToString();
        using var token = await browser.PostFormAsync("/connect/token", new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.AuthorizationCode, ["client_id"] = Portal, ["client_secret"] = clientSecret,
            ["redirect_uri"] = issuer.Callback, ["code"] = code, ["code_verifier"] = verifier,
        });
        using var payload = await IssuerHttp.ReadJsonAsync(token);
        return payload.RootElement.GetProperty("access_token").GetString()!;
    }

    private static async Task<HttpResponseMessage> ExchangeAsync(HttpClient http, LocalIssuer issuer, string token, string secret)
    {
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = GrantTypes.TokenExchange,
            ["tenant_hint"] = issuer.Organization,
            ["client_id"] = Portal,
            ["client_secret"] = secret,
            ["subject_token"] = token,
            ["subject_token_type"] = TokenTypeIdentifiers.AccessToken,
            ["target_tenant_id"] = issuer.OtherTenantId.ToString("D"),
            ["audience"] = SupportAudience,
            ["scope"] = SupportScope,
        });
        return await http.PostAsync("/connect/token", form);
    }

    private static async Task<HttpResponseMessage> InviteAsync(HttpClient http, Guid tenant, string token, Guid operationId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/u4/support/tenants/{tenant:D}/invitations")
        {
            Content = JsonContent.Create(new { operationId, email = "invited@example.test" }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> ReadUserAsync(HttpClient http, Guid user, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/users/{user:D}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> ReadPageAsync(HttpClient http, string path, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await http.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> DisableAsync(HttpClient http, Guid user, string token,
        string operation, string? match)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/users/{user:D}/disable");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Idempotency-Key", operation);
        if (match is not null)
        {
            request.Headers.IfMatch.ParseAdd(match);
        }
        return await http.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> CreateClientAsync(HttpClient http, string token, string operation, object input)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/clients") { Content = JsonContent.Create(input) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add("Idempotency-Key", operation);
        return await http.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> EditClientAsync(HttpClient http, string token, HttpMethod method,
        string client, string version, object? input)
    {
        using var request = new HttpRequestMessage(method, $"/api/v1/clients/{client}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.IfMatch.ParseAdd(version);
        if (input is not null)
        {
            request.Content = JsonContent.Create(input);
        }
        return await http.SendAsync(request);
    }
}
