using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityServer.Infrastructure.Persistence.Migrations.Tenant;

/// <inheritdoc />
public partial class _20261209080213_TenantAdministration : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "CreatedByUserId",
            table: "Invitations",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "AdministrativeAudit",
            columns: table => new
            {
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SafePayload = table.Column<string>(type: "nvarchar(max)", maxLength: 4096, nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                DeliveredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                RetryAfter = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Attempts = table.Column<int>(type: "int", nullable: false),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AdministrativeAudit", x => new { x.TenantId, x.EventId });
            });

        migrationBuilder.CreateTable(
            name: "WriteFences",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Generation = table.Column<long>(type: "bigint", nullable: false),
                Closed = table.Column<bool>(type: "bit", nullable: false),
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                VerificationDigest = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WriteFences", x => x.TenantId);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Invitations_TenantId_CreatedByUserId",
            table: "Invitations",
            columns: new[] { "TenantId", "CreatedByUserId" });

        migrationBuilder.CreateIndex(
            name: "IX_AdministrativeAudit_TenantId_DeliveredAt_RetryAfter",
            table: "AdministrativeAudit",
            columns: new[] { "TenantId", "DeliveredAt", "RetryAfter" });

        migrationBuilder.AddForeignKey(
            name: "FK_Invitations_Users_TenantId_CreatedByUserId",
            table: "Invitations",
            columns: new[] { "TenantId", "CreatedByUserId" },
            principalTable: "Users",
            principalColumns: new[] { "TenantId", "UserId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Invitations_Users_TenantId_CreatedByUserId",
            table: "Invitations");

        migrationBuilder.DropTable(
            name: "AdministrativeAudit");

        migrationBuilder.DropTable(
            name: "WriteFences");

        migrationBuilder.DropIndex(
            name: "IX_Invitations_TenantId_CreatedByUserId",
            table: "Invitations");

        migrationBuilder.DropColumn(
            name: "CreatedByUserId",
            table: "Invitations");
    }
}
