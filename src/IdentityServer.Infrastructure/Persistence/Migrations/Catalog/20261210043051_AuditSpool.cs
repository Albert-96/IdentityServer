using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityServer.Infrastructure.Persistence.Migrations.Catalog;

/// <inheritdoc />
public partial class _20261210043051_AuditSpool : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AuditSpool",
            columns: table => new
            {
                EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PayloadDigest = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                SafePayload = table.Column<string>(type: "nvarchar(max)", maxLength: 4096, nullable: true),
                ReceivedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                State = table.Column<int>(type: "int", nullable: false),
                BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                AttemptedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                AcceptedCount = table.Column<int>(type: "int", nullable: true),
                RejectedCount = table.Column<int>(type: "int", nullable: true),
                ReconciledBy = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ReconciledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Disposition = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuditSpool", x => x.EventId);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuditSpool_State_ReceivedAt",
            table: "AuditSpool",
            columns: new[] { "State", "ReceivedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AuditSpool");
    }
}
