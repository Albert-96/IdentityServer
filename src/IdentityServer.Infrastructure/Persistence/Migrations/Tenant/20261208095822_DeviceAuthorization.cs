using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityServer.Infrastructure.Persistence.Migrations.Tenant;

/// <inheritdoc />
public partial class _20261208095822_DeviceAuthorization : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "DeviceAuthorizations",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TransactionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ClientId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false, collation: "Latin1_General_100_BIN2"),
                UserCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                Scope = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Audience = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                ProofBinding = table.Column<string>(type: "nvarchar(43)", maxLength: 43, nullable: true),
                Status = table.Column<int>(type: "int", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                NextPollAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                PollIntervalSeconds = table.Column<int>(type: "int", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_DeviceAuthorizations", x => new { x.TenantId, x.TransactionId });
            });

        migrationBuilder.CreateIndex(
            name: "IX_DeviceAuthorizations_TenantId_ExpiresAt",
            table: "DeviceAuthorizations",
            columns: new[] { "TenantId", "ExpiresAt" });

        migrationBuilder.CreateIndex(
            name: "IX_DeviceAuthorizations_TenantId_UserCode",
            table: "DeviceAuthorizations",
            columns: new[] { "TenantId", "UserCode" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_DeviceAuthorizations_TenantId_UserId",
            table: "DeviceAuthorizations",
            columns: new[] { "TenantId", "UserId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "DeviceAuthorizations");
    }
}
