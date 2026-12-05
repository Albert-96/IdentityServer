# IdentityServer

OpenIddict Identity Server

## Run and test in Visual Studio

Open `IdentityServer.slnx` in Visual Studio on Windows. Use the **ASP.NET and web development** workload and a Visual Studio version that supports the .NET SDK pinned in `global.json` (11.0.100). For the full walkthrough, install Node.js 24 with npm and start local SQL Server and Redis.

| Project | How to run it |
| --- | --- |
| `IdentityServer.Host` | Select its **localhost** launch profile. It listens at `https://localhost:7443`. |
| `IdentityServer.Ui` | Build the Angular bundle from **Tools** as described below. The host serves it at `/admin/clients` and during browser sign-in. |
| `IdentityServer.SampleApi` | Select its **localhost** launch profile. It listens at `https://localhost:7445`. |
| `IdentityServer.SampleClient` | Select its **localhost** launch profile. It listens at `https://localhost:7444`. |
| `IdentityServer.Domain`, `IdentityServer.Application`, `IdentityServer.Infrastructure` | Use **Build > Build Solution**. The host and tests exercise these class libraries. |

### First run and client registration

1. Complete [the one-time setup](#one-time-local-setup) to build the UI, seed SQL Server, and generate the host's local certificate settings. If Visual Studio prompts you to trust the localhost ASP.NET Core development certificate, accept it for this local run.
2. In **Solution Explorer**, right-click `IdentityServer.Host` and select **Set as Startup Project**. Select **localhost** next to the Start button, then press **F5**. Open [the health endpoint](https://localhost:7443/health/live) and expect HTTP 200.
3. Open [the client registration page](https://localhost:7443/admin/clients). Sign in with organization code `local`, email `admin@example.test`, and the local-only demo password `LocalDemo-Only-2026!`.
4. Register client ID `local-sample` with display name `Local sample`, sign-in callback URL `https://localhost:7444/signin-oidc`, and scopes `openid sample.read`. Leave the optional post-logout callback empty. Copy the issued client secret.
5. Press **Shift+F5** to stop the host. In `IdentityServer.SampleClient`, add `appsettings.Development.json` beside the project file using **Add > New Item**. Paste the issued secret in place of `PASTE_ISSUED_SECRET`.

```json
{
  "Sample": {
    "ClientSecret": "PASTE_ISSUED_SECRET"
  }
}
```

The three backend projects ship with `appsettings.json` for shared settings, including the sample API's tenant and scope. Use the corresponding project's ignored `appsettings.Development.json` for workstation-specific overrides.

### Start all three projects with F5

1. Right-click the solution in **Solution Explorer** and select **Configure Startup Projects**.
2. Create a profile named **Local manual test** and choose **Multiple startup projects**. Set **Action** to **Start** and **Debug Target** to **localhost** for `IdentityServer.Host`, `IdentityServer.SampleApi`, and `IdentityServer.SampleClient`, in that order. Set the remaining actions to **None**. Leave **Share Profile** unchecked to save the profile for your user.
3. Select **Local manual test** in the toolbar and press **F5**. To run a single service under the debugger, right-click its project and use **Debug > Start New Instance**. Keep the issuer and API running when testing sign-in through the sample client. [Visual Studio startup project documentation](https://learn.microsoft.com/en-us/visualstudio/ide/how-to-set-multiple-startup-projects)
4. Open [the sample API directly](https://localhost:7445/resource) and expect HTTP 401. In a private browser window, open [the sample client](https://localhost:7444/), select **Sign in**, and use the seeded email and password. Select **Allow** on the consent screen. The browser should return to the sample home page.
5. Select **Call the sample API** and expect HTTP 200 with `{"allowed":true}`. Return to the home page and select **Call as another organization**. Expect HTTP 403 with `{"allowed":false}`. Use **Shift+F5** to stop the services.

### One-time local setup

#### Build the Angular UI

In Visual Studio, open **Tools > External Tools**, click **Add**, and enter these values. Check **Use Output window**, save, and select **Tools > Build IdentityServer UI**. Reuse the menu item after UI changes. [Visual Studio External Tools documentation](https://learn.microsoft.com/en-us/visualstudio/ide/managing-external-tools)

| Field | Value |
| --- | --- |
| Title | `Build IdentityServer UI` |
| Command | `C:\Windows\System32\cmd.exe` |
| Arguments | `/d /c "npm.cmd --prefix src/IdentityServer.Ui ci && npm.cmd --prefix src/IdentityServer.Ui run build"` |
| Initial directory | `$(SolutionDir)` |

The build writes to `src/IdentityServer.Ui/dist/browser`, which the host serves in Development. If the machine has no trusted ASP.NET Core development certificate and Visual Studio does not prompt to trust one, add another External Tools entry using the installed `dotnet.exe` and arguments `dev-certs https --trust`, then run that menu item and accept the Windows trust prompt. [ASP.NET Core HTTPS certificate documentation](https://learn.microsoft.com/en-us/aspnet/core/security/enforcing-ssl#trust-the-aspnet-core-https-development-certificate)

#### Create and seed the local databases

1. Connect to a local SQL Server instance in SQL Server Management Studio with a login that can create databases.
2. Open [`tools/Initialize-LocalDatabase.sql`](tools/Initialize-LocalDatabase.sql), choose **Query > SQLCMD Mode**, then select **Execute**. The script creates `IdentityServer_U1_Test_Catalog_Local` and `IdentityServer_U1_Test_Pooled_Local`, applies their EF Core schema, and inserts the sample tenants, login, registration permission, and API scope. It can be run again on the same local fixture.
3. The host's [`appsettings.json`](src/IdentityServer.Host/appsettings.json) defaults to SQL Server on `localhost` with Windows authentication and Redis at `127.0.0.1:6379`. If you use a different instance, override `ConnectionStrings:Catalog`, `ConnectionStrings:Pooled`, or `IdentityServer:Redis` in the host's development settings after generating them below.

#### Apply pending migrations during startup

In the host's [`appsettings.json`](src/IdentityServer.Host/appsettings.json), set `IdentityServer:ApplyMigrationsOnStartup` to `true` and press **F5**. The host checks the catalog first, then the pooled database and any other tenant database routes listed in the catalog. It applies pending EF Core migrations before accepting requests and logs the result for each route. Use a SQL login with permission to migrate those databases and create any that are missing.

The default is `false`, which skips the startup migration check. The startup flag manages the schema. Run the SQL setup script for the local demo users and other sample data.

#### Generate local issuer certificates

In **Tools > External Tools**, add a menu item using the installed PowerShell 7 executable (`pwsh.exe`). Enable **Use Output window**, save, and run **Tools > Create IdentityServer certificates** once.

| Field | Value |
| --- | --- |
| Title | `Create IdentityServer certificates` |
| Command | Full path to `pwsh.exe` |
| Arguments | `-NoProfile -File tools/Initialize-LocalCertificates.ps1` |
| Initial directory | `$(SolutionDir)` |

This creates the signing and encryption certificates and key-ring directory under your local application data folder, then writes the paths and passwords to the host's ignored `appsettings.Development.json`. Use the **localhost** launch profile to load those settings.

### Run automated tests in Visual Studio

1. Choose **Debug** in the configuration selector and run **Build > Build Solution**. Open **Test > Test Explorer**, group by **Project**, and run `IdentityServer.U1.Tests` for unit tests.
2. For `IdentityServer.U1.IntegrationTests` and `IdentityServer.U1.BrowserTests`, stop any manual debug session and save the following as a local `IdentityServer.local.runsettings` file. In Visual Studio, choose **Test > Configure Run Settings > Select Solution Wide runsettings File** and select it. These tests start any app processes they need and create their own disposable SQL databases. [Visual Studio test settings documentation](https://learn.microsoft.com/en-us/visualstudio/test/configure-unit-tests-by-using-a-dot-runsettings-file)
3. For the browser tests, build the Angular UI and install Chromium through another **External Tools** entry. Use the installed `pwsh.exe` as **Command**, `-File tests/IdentityServer.U1.BrowserTests/bin/Debug/net11.0/playwright.ps1 install chromium` as **Arguments**, and `$(SolutionDir)` as **Initial directory**. Run that menu item once after building, then run the browser test project in **Test Explorer**.
4. To run the Angular unit tests from **Tools**, add an entry using the same **Command** and **Initial directory** as **Build IdentityServer UI**, with arguments `/d /c "npm.cmd --prefix src/IdentityServer.Ui run test:u1"`.

```xml
<RunSettings>
  <RunConfiguration>
    <EnvironmentVariables>
      <IDENTITYSERVER_CATALOG_TEST_CONNECTION>Server=localhost;Integrated Security=true;Encrypt=true;TrustServerCertificate=true</IDENTITYSERVER_CATALOG_TEST_CONNECTION>
      <IDENTITYSERVER_POOLED_TEST_CONNECTION>Server=localhost;Integrated Security=true;Encrypt=true;TrustServerCertificate=true</IDENTITYSERVER_POOLED_TEST_CONNECTION>
      <IDENTITYSERVER_REDIS_TEST_ENDPOINT>127.0.0.1:6379</IDENTITYSERVER_REDIS_TEST_ENDPOINT>
    </EnvironmentVariables>
  </RunConfiguration>
</RunSettings>
```
