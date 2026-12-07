using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace IdentityServer.Infrastructure.Persistence.Migrations.Tenant;

/// <inheritdoc />
public partial class _20261205113327_Accounts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (
                SELECT 1
                FROM [Users]
                GROUP BY [TenantId], UPPER(LTRIM(RTRIM([Email])))
                HAVING COUNT_BIG(*) > 1
            )
                THROW 50001, 'Account schema upgrade requires resolving duplicate normalized tenant email addresses.', 1;
            """);

        migrationBuilder.AlterColumn<string>(
            name: "CredentialReference",
            table: "Users",
            type: "nvarchar(1024)",
            maxLength: 1024,
            nullable: true,
            oldClrType: typeof(string),
            oldType: "nvarchar(1024)",
            oldMaxLength: 1024);

        migrationBuilder.AddColumn<long>(
            name: "CredentialVersion",
            table: "Users",
            type: "bigint",
            nullable: false,
            defaultValue: 0L);

        migrationBuilder.AddColumn<int>(
            name: "FailedCredentialAttempts",
            table: "Users",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "LockoutUntil",
            table: "Users",
            type: "datetimeoffset",
            nullable: true);

        migrationBuilder.AddColumn<long>(
            name: "CredentialVersion",
            table: "OpenIddictTokens",
            type: "bigint",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "SessionId",
            table: "OpenIddictTokens",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "NormalizedEmail",
            table: "Users",
            type: "nvarchar(254)",
            maxLength: 254,
            nullable: true,
            computedColumnSql: "UPPER(LTRIM(RTRIM([Email])))",
            stored: true);

        migrationBuilder.CreateTable(
            name: "AccountProofs",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Purpose = table.Column<int>(type: "int", nullable: false),
                DestinationBinding = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                ProofVerifier = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AccountProofs", x => new { x.TenantId, x.UserId, x.OperationId, x.Purpose });
                table.ForeignKey(
                    name: "FK_AccountProofs_Users_TenantId_UserId",
                    columns: x => new { x.TenantId, x.UserId },
                    principalTable: "Users",
                    principalColumns: new[] { "TenantId", "UserId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "Authenticators",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AuthenticatorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Method = table.Column<int>(type: "int", nullable: false),
                ProtectedMaterial = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                LastAcceptedStep = table.Column<long>(type: "bigint", nullable: true),
                CredentialId = table.Column<byte[]>(type: "varbinary(1023)", maxLength: 1023, nullable: true),
                PublicKey = table.Column<byte[]>(type: "varbinary(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Authenticators", x => new { x.TenantId, x.AuthenticatorId });
                table.ForeignKey(
                    name: "FK_Authenticators_Users_TenantId_UserId",
                    columns: x => new { x.TenantId, x.UserId },
                    principalTable: "Users",
                    principalColumns: new[] { "TenantId", "UserId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "IdentityProviders",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProviderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Authority = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false, collation: "Latin1_General_100_BIN2"),
                ClientId = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                SecretReference = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: true),
                ClaimMapping = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                Revision = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IdentityProviders", x => new { x.TenantId, x.ProviderId });
            });

        migrationBuilder.CreateTable(
            name: "Invitations",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InvitationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InviteeEmail = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: false),
                PendingUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                ProofVerifier = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                RedeemedUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                Status = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Invitations", x => new { x.TenantId, x.InvitationId });
                table.ForeignKey(
                    name: "FK_Invitations_Users_TenantId_PendingUserId",
                    columns: x => new { x.TenantId, x.PendingUserId },
                    principalTable: "Users",
                    principalColumns: new[] { "TenantId", "UserId" });
                table.ForeignKey(
                    name: "FK_Invitations_Users_TenantId_RedeemedUserId",
                    columns: x => new { x.TenantId, x.RedeemedUserId },
                    principalTable: "Users",
                    principalColumns: new[] { "TenantId", "UserId" });
            });

        migrationBuilder.CreateTable(
            name: "PrivacyRequests",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SubjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Operation = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                PolicyRevision = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                VerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                StoreProgress = table.Column<int>(type: "int", nullable: false),
                CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                LeaseUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PrivacyRequests", x => new { x.TenantId, x.RequestId });
            });

        migrationBuilder.CreateTable(
            name: "RecoveryOperations",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StatusVerifier = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                CredentialVersionCutoff = table.Column<long>(type: "bigint", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                LeaseUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RecoveryOperations", x => new { x.TenantId, x.OperationId });
                table.ForeignKey(
                    name: "FK_RecoveryOperations_Users_TenantId_UserId",
                    columns: x => new { x.TenantId, x.UserId },
                    principalTable: "Users",
                    principalColumns: new[] { "TenantId", "UserId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "UserLogins",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LoginId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProviderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ValidatedIssuer = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false, collation: "Latin1_General_100_BIN2"),
                ExternalSubject = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false, collation: "Latin1_General_100_BIN2")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_UserLogins", x => new { x.TenantId, x.LoginId });
                table.ForeignKey(
                    name: "FK_UserLogins_IdentityProviders_TenantId_ProviderId",
                    columns: x => new { x.TenantId, x.ProviderId },
                    principalTable: "IdentityProviders",
                    principalColumns: new[] { "TenantId", "ProviderId" });
                table.ForeignKey(
                    name: "FK_UserLogins_Users_TenantId_UserId",
                    columns: x => new { x.TenantId, x.UserId },
                    principalTable: "Users",
                    principalColumns: new[] { "TenantId", "UserId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PrivacyArtifacts",
            columns: table => new
            {
                TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ArtifactId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Kind = table.Column<int>(type: "int", nullable: false),
                PrivateStorageReference = table.Column<string>(type: "nvarchar(512)", maxLength: 512, nullable: false),
                ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                PublishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                DeletionStatus = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PrivacyArtifacts", x => new { x.TenantId, x.ArtifactId });
                table.ForeignKey(
                    name: "FK_PrivacyArtifacts_PrivacyRequests_TenantId_RequestId",
                    columns: x => new { x.TenantId, x.RequestId },
                    principalTable: "PrivacyRequests",
                    principalColumns: new[] { "TenantId", "RequestId" },
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Users_TenantId_NormalizedEmail",
            table: "Users",
            columns: new[] { "TenantId", "NormalizedEmail" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_OpenIddictTokens_TenantId_SessionId_CredentialVersion",
            table: "OpenIddictTokens",
            columns: new[] { "TenantId", "SessionId", "CredentialVersion" });

        migrationBuilder.CreateIndex(
            name: "IX_AccountProofs_TenantId_UserId_Purpose_Status_ExpiresAt",
            table: "AccountProofs",
            columns: new[] { "TenantId", "UserId", "Purpose", "Status", "ExpiresAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Authenticators_TenantId_CredentialId",
            table: "Authenticators",
            columns: new[] { "TenantId", "CredentialId" },
            unique: true,
            filter: "[CredentialId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_Authenticators_TenantId_UserId_Method_Status",
            table: "Authenticators",
            columns: new[] { "TenantId", "UserId", "Method", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_Invitations_TenantId_PendingUserId",
            table: "Invitations",
            columns: new[] { "TenantId", "PendingUserId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Invitations_TenantId_RedeemedUserId",
            table: "Invitations",
            columns: new[] { "TenantId", "RedeemedUserId" });

        migrationBuilder.CreateIndex(
            name: "IX_Invitations_TenantId_Status_ExpiresAt",
            table: "Invitations",
            columns: new[] { "TenantId", "Status", "ExpiresAt" });

        migrationBuilder.CreateIndex(
            name: "IX_PrivacyArtifacts_TenantId_DeletionStatus_ExpiresAt",
            table: "PrivacyArtifacts",
            columns: new[] { "TenantId", "DeletionStatus", "ExpiresAt" });

        migrationBuilder.CreateIndex(
            name: "IX_PrivacyArtifacts_TenantId_RequestId_Kind",
            table: "PrivacyArtifacts",
            columns: new[] { "TenantId", "RequestId", "Kind" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PrivacyRequests_TenantId_Status_LeaseUntil",
            table: "PrivacyRequests",
            columns: new[] { "TenantId", "Status", "LeaseUntil" });

        migrationBuilder.CreateIndex(
            name: "IX_PrivacyRequests_TenantId_SubjectId_RequestId",
            table: "PrivacyRequests",
            columns: new[] { "TenantId", "SubjectId", "RequestId" });

        migrationBuilder.CreateIndex(
            name: "IX_RecoveryOperations_TenantId_Status_LeaseUntil_ExpiresAt",
            table: "RecoveryOperations",
            columns: new[] { "TenantId", "Status", "LeaseUntil", "ExpiresAt" });

        migrationBuilder.CreateIndex(
            name: "IX_RecoveryOperations_TenantId_UserId",
            table: "RecoveryOperations",
            columns: new[] { "TenantId", "UserId" });

        migrationBuilder.CreateIndex(
            name: "IX_UserLogins_TenantId_ProviderId",
            table: "UserLogins",
            columns: new[] { "TenantId", "ProviderId" });

        migrationBuilder.CreateIndex(
            name: "IX_UserLogins_TenantId_UserId",
            table: "UserLogins",
            columns: new[] { "TenantId", "UserId" });

        migrationBuilder.CreateIndex(
            name: "IX_UserLogins_TenantId_ValidatedIssuer_ExternalSubject",
            table: "UserLogins",
            columns: new[] { "TenantId", "ValidatedIssuer", "ExternalSubject" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AccountProofs");

        migrationBuilder.DropTable(
            name: "Authenticators");

        migrationBuilder.DropTable(
            name: "Invitations");

        migrationBuilder.DropTable(
            name: "PrivacyArtifacts");

        migrationBuilder.DropTable(
            name: "RecoveryOperations");

        migrationBuilder.DropTable(
            name: "UserLogins");

        migrationBuilder.DropTable(
            name: "PrivacyRequests");

        migrationBuilder.DropTable(
            name: "IdentityProviders");

        migrationBuilder.DropIndex(
            name: "IX_Users_TenantId_NormalizedEmail",
            table: "Users");

        migrationBuilder.DropIndex(
            name: "IX_OpenIddictTokens_TenantId_SessionId_CredentialVersion",
            table: "OpenIddictTokens");

        migrationBuilder.DropColumn(
            name: "NormalizedEmail",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "CredentialVersion",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "FailedCredentialAttempts",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "LockoutUntil",
            table: "Users");

        migrationBuilder.DropColumn(
            name: "CredentialVersion",
            table: "OpenIddictTokens");

        migrationBuilder.DropColumn(
            name: "SessionId",
            table: "OpenIddictTokens");

        migrationBuilder.AlterColumn<string>(
            name: "CredentialReference",
            table: "Users",
            type: "nvarchar(1024)",
            maxLength: 1024,
            nullable: false,
            defaultValue: "",
            oldClrType: typeof(string),
            oldType: "nvarchar(1024)",
            oldMaxLength: 1024,
            oldNullable: true);
    }
}
