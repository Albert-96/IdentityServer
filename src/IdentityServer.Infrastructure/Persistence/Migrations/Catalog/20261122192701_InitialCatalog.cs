using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityServer.Infrastructure.Persistence.Migrations.Catalog;

/// <inheritdoc />
public partial class _20261122192701_InitialCatalog : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Tenants",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Slug = table.Column<string>(type: "nvarchar(63)", maxLength: 63, nullable: false),
                DisplayName = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                IsolationTier = table.Column<int>(type: "int", nullable: false),
                Region = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
                ConnectionReference = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Tenants", x => x.TenantId);
            });

        migrationBuilder.CreateTable(
            name: "EmailDomains",
            columns: table => new
            {
                MappingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Domain = table.Column<string>(type: "nvarchar(253)", maxLength: 253, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EmailDomains", x => x.MappingId);
                table.ForeignKey(
                    name: "FK_EmailDomains_Tenants_TenantId",
                    column: x => x.TenantId,
                    principalTable: "Tenants",
                    principalColumn: "TenantId",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_EmailDomains_Domain_TenantId",
            table: "EmailDomains",
            columns: new[] { "Domain", "TenantId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EmailDomains_TenantId",
            table: "EmailDomains",
            column: "TenantId");

        migrationBuilder.CreateIndex(
            name: "IX_Tenants_Slug",
            table: "Tenants",
            column: "Slug",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "EmailDomains");

        migrationBuilder.DropTable(
            name: "Tenants");
    }
}
