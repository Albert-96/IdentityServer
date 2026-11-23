using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityServer.Infrastructure.Persistence.Migrations.Tenant;

/// <inheritdoc />
public partial class _20261122192706_InitialTenant : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ApiResources",
            columns: table => new
            {
                ResourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                TokenPolicy = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApiResources", x => new { x.TenantId, x.ResourceId });
            });

        migrationBuilder.CreateTable(
            name: "OpenIddictApplications",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FirstParty = table.Column<bool>(type: "bit", nullable: false),
                ApplicationType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                ClientId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true, collation: "Latin1_General_100_BIN2"),
                ClientSecret = table.Column<string>(type: "nvarchar(max)", nullable: true),
                ClientType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                ConcurrencyToken = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                ConsentType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                DisplayName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                DisplayNames = table.Column<string>(type: "nvarchar(max)", nullable: true),
                JsonWebKeySet = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Permissions = table.Column<string>(type: "nvarchar(max)", nullable: true),
                PostLogoutRedirectUris = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Properties = table.Column<string>(type: "nvarchar(max)", nullable: true),
                RedirectUris = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Requirements = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Settings = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OpenIddictApplications", x => x.Id);
                table.UniqueConstraint("AK_OpenIddictApplications_TenantId_Id", x => new { x.TenantId, x.Id });
            });

        migrationBuilder.CreateTable(
            name: "Users",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                UserName = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                AccountKind = table.Column<int>(type: "int", nullable: false),
                CredentialReference = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => new { x.TenantId, x.UserId });
            });

        migrationBuilder.CreateTable(
            name: "OpenIddictScopes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Claims = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ResourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ConcurrencyToken = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                Description = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Descriptions = table.Column<string>(type: "nvarchar(max)", nullable: true),
                DisplayName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                DisplayNames = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true, collation: "Latin1_General_100_BIN2"),
                Properties = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Resources = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OpenIddictScopes", x => x.Id);
                table.ForeignKey(
                    name: "FK_OpenIddictScopes_ApiResources_TenantId_ResourceId",
                    columns: x => new { x.TenantId, x.ResourceId },
                    principalTable: "ApiResources",
                    principalColumns: new[] { "TenantId", "ResourceId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "AdminRoleGrants",
            columns: table => new
            {
                RoleGrantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PrincipalId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantScope = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Role = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                Permissions = table.Column<string>(type: "nvarchar(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdminRoleGrants", x => x.RoleGrantId);
                table.ForeignKey(
                    name: "FK_AdminRoleGrants_Users_TenantScope_PrincipalId",
                    columns: x => new { x.TenantScope, x.PrincipalId },
                    principalTable: "Users",
                    principalColumns: new[] { "TenantId", "UserId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "OpenIddictAuthorizations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ConcurrencyToken = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                CreationDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                Properties = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Scopes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                Subject = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                Type = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OpenIddictAuthorizations", x => x.Id);
                table.UniqueConstraint("AK_OpenIddictAuthorizations_TenantId_Id", x => new { x.TenantId, x.Id });
                table.ForeignKey(
                    name: "FK_OpenIddictAuthorizations_OpenIddictApplications_TenantId_ApplicationId",
                    columns: x => new { x.TenantId, x.ApplicationId },
                    principalTable: "OpenIddictApplications",
                    principalColumns: new[] { "TenantId", "Id" });
                table.ForeignKey(
                    name: "FK_OpenIddictAuthorizations_Users_TenantId_UserId",
                    columns: x => new { x.TenantId, x.UserId },
                    principalTable: "Users",
                    principalColumns: new[] { "TenantId", "UserId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "OpenIddictTokens",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                AuthorizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ConcurrencyToken = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                CreationDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                ExpirationDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                Payload = table.Column<string>(type: "nvarchar(max)", nullable: true),
                Properties = table.Column<string>(type: "nvarchar(max)", nullable: true),
                RedemptionDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                ReferenceId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                Status = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                Subject = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                Type = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OpenIddictTokens", x => x.Id);
                table.ForeignKey(
                    name: "FK_OpenIddictTokens_OpenIddictApplications_TenantId_ApplicationId",
                    columns: x => new { x.TenantId, x.ApplicationId },
                    principalTable: "OpenIddictApplications",
                    principalColumns: new[] { "TenantId", "Id" });
                table.ForeignKey(
                    name: "FK_OpenIddictTokens_OpenIddictAuthorizations_TenantId_AuthorizationId",
                    columns: x => new { x.TenantId, x.AuthorizationId },
                    principalTable: "OpenIddictAuthorizations",
                    principalColumns: new[] { "TenantId", "Id" });
            });

        migrationBuilder.CreateIndex(
            name: "IX_AdminRoleGrants_TenantScope_PrincipalId_Role",
            table: "AdminRoleGrants",
            columns: new[] { "TenantScope", "PrincipalId", "Role" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ApiResources_TenantId_Name",
            table: "ApiResources",
            columns: new[] { "TenantId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictApplications_TenantId_ClientId",
            table: "OpenIddictApplications",
            columns: new[] { "TenantId", "ClientId" },
            unique: true,
            filter: "[ClientId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictAuthorizations_ApplicationId_Status_Subject_Type",
            table: "OpenIddictAuthorizations",
            columns: new[] { "ApplicationId", "Status", "Subject", "Type" });

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictAuthorizations_TenantId_ApplicationId",
            table: "OpenIddictAuthorizations",
            columns: new[] { "TenantId", "ApplicationId" });

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictAuthorizations_TenantId_Subject",
            table: "OpenIddictAuthorizations",
            columns: new[] { "TenantId", "Subject" });

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictAuthorizations_TenantId_UserId",
            table: "OpenIddictAuthorizations",
            columns: new[] { "TenantId", "UserId" });

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictScopes_TenantId_Name",
            table: "OpenIddictScopes",
            columns: new[] { "TenantId", "Name" },
            unique: true,
            filter: "[Name] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictScopes_TenantId_ResourceId",
            table: "OpenIddictScopes",
            columns: new[] { "TenantId", "ResourceId" });

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictTokens_ApplicationId_Status_Subject_Type",
            table: "OpenIddictTokens",
            columns: new[] { "ApplicationId", "Status", "Subject", "Type" });

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictTokens_ReferenceId",
            table: "OpenIddictTokens",
            column: "ReferenceId",
            unique: true,
            filter: "[ReferenceId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictTokens_TenantId_ApplicationId",
            table: "OpenIddictTokens",
            columns: new[] { "TenantId", "ApplicationId" });

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictTokens_TenantId_AuthorizationId",
            table: "OpenIddictTokens",
            columns: new[] { "TenantId", "AuthorizationId" });

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictTokens_TenantId_Subject",
            table: "OpenIddictTokens",
            columns: new[] { "TenantId", "Subject" });

        migrationBuilder.CreateIndex(
            name: "IX_Users_TenantId_UserName",
            table: "Users",
            columns: new[] { "TenantId", "UserName" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AdminRoleGrants");

        migrationBuilder.DropTable(
            name: "OpenIddictScopes");

        migrationBuilder.DropTable(
            name: "OpenIddictTokens");

        migrationBuilder.DropTable(
            name: "ApiResources");

        migrationBuilder.DropTable(
            name: "OpenIddictAuthorizations");

        migrationBuilder.DropTable(
            name: "OpenIddictApplications");

        migrationBuilder.DropTable(
            name: "Users");
    }
}
