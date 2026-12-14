using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityServer.Infrastructure.Persistence.Migrations.Tenant;

/// <inheritdoc />
public partial class _20261209130300_TenantApiReplay : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TenantApiReplays",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OperationKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                RequestDigest = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                ProtectedResponse = table.Column<string>(type: "nvarchar(max)", maxLength: 4096, nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TenantApiReplays", x => new { x.TenantId, x.OperationKey });
            });

        migrationBuilder.CreateIndex(
            name: "IX_TenantApiReplays_TenantId_ExpiresAt",
            table: "TenantApiReplays",
            columns: new[] { "TenantId", "ExpiresAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TenantApiReplays");
    }
}
