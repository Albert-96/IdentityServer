using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityServer.Infrastructure.Persistence.Migrations.Catalog;

/// <inheritdoc />
public partial class _20261209080115_TenantAdministration : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>(
            name: "AdmissionGeneration",
            table: "Tenants",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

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
            name: "EmployeeSupportRequests",
            columns: table => new
            {
                RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EmployeeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TargetTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Outcome = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                TokenExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EmployeeSupportRequests", x => x.RequestId);
            });

        migrationBuilder.CreateTable(
            name: "LifecycleOperations",
            columns: table => new
            {
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Kind = table.Column<int>(type: "int", nullable: false),
                Phase = table.Column<int>(type: "int", nullable: false),
                WindowStartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                WindowEndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                SourceRoute = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                TargetRoute = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                VerificationDigest = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                AdmissionGeneration = table.Column<long>(type: "bigint", nullable: false),
                CutOverAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LifecycleOperations", x => x.OperationId);
                table.ForeignKey(
                    name: "FK_LifecycleOperations_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "TenantId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AdministrativeAudit_DeliveredAt_RetryAfter",
            table: "AdministrativeAudit",
            columns: new[] { "DeliveredAt", "RetryAfter" });

        migrationBuilder.CreateIndex(
            name: "IX_EmployeeSupportRequests_TargetTenantId_OccurredAt",
            table: "EmployeeSupportRequests",
            columns: new[] { "TargetTenantId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_LifecycleOperations_TenantId_Phase",
            table: "LifecycleOperations",
            columns: new[] { "TenantId", "Phase" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AdministrativeAudit");

        migrationBuilder.DropTable(
            name: "EmployeeSupportRequests");

        migrationBuilder.DropTable(
            name: "LifecycleOperations");

        migrationBuilder.DropColumn(
            name: "AdmissionGeneration",
            table: "Tenants");
    }
}
