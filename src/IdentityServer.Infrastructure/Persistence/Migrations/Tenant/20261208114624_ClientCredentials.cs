using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityServer.Infrastructure.Persistence.Migrations.Tenant;

/// <inheritdoc />
public partial class _20261208114624_ClientCredentials : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ClientCredentials",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ApplicationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CredentialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                VerificationMaterial = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true),
                Status = table.Column<int>(type: "int", nullable: false),
                ActivatesAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ClientCredentials", x => new { x.TenantId, x.ApplicationId, x.CredentialId });
                table.ForeignKey(
                    name: "FK_ClientCredentials_OpenIddictApplications_TenantId_ApplicationId",
                    columns: x => new { x.TenantId, x.ApplicationId },
                    principalTable: "OpenIddictApplications",
                    principalColumns: new[] { "TenantId", "Id" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ClientCredentials_TenantId_ApplicationId_OperationId",
            table: "ClientCredentials",
            columns: new[] { "TenantId", "ApplicationId", "OperationId" },
            unique: true,
            filter: "[OperationId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_ClientCredentials_TenantId_ApplicationId_Status",
            table: "ClientCredentials",
            columns: new[] { "TenantId", "ApplicationId", "Status" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ClientCredentials");
    }
}
