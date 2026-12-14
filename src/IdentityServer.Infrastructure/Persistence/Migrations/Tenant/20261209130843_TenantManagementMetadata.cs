using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityServer.Infrastructure.Persistence.Migrations.Tenant;

/// <inheritdoc />
public partial class _20261209130843_TenantManagementMetadata : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "AlwaysRequireConsent",
            table: "OpenIddictScopes",
            type: "bit",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<string>(
            name: "DisplayName",
            table: "IdentityProviders",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AlterColumn<string>(
            name: "Name",
            table: "ApiResources",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(128)",
            oldMaxLength: 128);

        migrationBuilder.AddColumn<string>(
            name: "DisplayName",
            table: "ApiResources",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "AlwaysRequireConsent",
            table: "OpenIddictScopes");

        migrationBuilder.DropColumn(
            name: "DisplayName",
            table: "IdentityProviders");

        migrationBuilder.DropColumn(
            name: "DisplayName",
            table: "ApiResources");

        migrationBuilder.AlterColumn<string>(
            name: "Name",
            table: "ApiResources",
            type: "nvarchar(128)",
            maxLength: 128,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "nvarchar(200)",
            oldMaxLength: 200);
    }
}
