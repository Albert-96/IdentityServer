-- Run against a local SQL Server with SSMS SQLCMD Mode enabled.
-- The two schema sections were generated from the EF Core catalog and tenant migrations.
-- Regenerate those sections when migrations change. The demo rows below them are maintained here.
:ON ERROR EXIT

USE [master];
GO

IF DB_ID(N'IdentityServer_U1_Test_Catalog_Local') IS NULL
    EXEC(N'CREATE DATABASE [IdentityServer_U1_Test_Catalog_Local];');
IF DB_ID(N'IdentityServer_U1_Test_Pooled_Local') IS NULL
    EXEC(N'CREATE DATABASE [IdentityServer_U1_Test_Pooled_Local];');
GO

USE [IdentityServer_U1_Test_Catalog_Local];
GO
-- SQL Server requires these session options for the migration's filtered indexes.
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET QUOTED_IDENTIFIER ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT ON;
SET NOCOUNT ON;
GO

IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192701_InitialCatalog'
)
BEGIN
    CREATE TABLE [Tenants] (
        [TenantId] uniqueidentifier NOT NULL,
        [Slug] nvarchar(63) NOT NULL,
        [DisplayName] nvarchar(160) NOT NULL,
        [Status] int NOT NULL,
        [IsolationTier] int NOT NULL,
        [Region] nvarchar(32) NULL,
        [ConnectionReference] nvarchar(128) NOT NULL,
        CONSTRAINT [PK_Tenants] PRIMARY KEY ([TenantId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192701_InitialCatalog'
)
BEGIN
    CREATE TABLE [EmailDomains] (
        [MappingId] uniqueidentifier NOT NULL,
        [TenantId] uniqueidentifier NOT NULL,
        [Domain] nvarchar(253) NOT NULL,
        CONSTRAINT [PK_EmailDomains] PRIMARY KEY ([MappingId]),
        CONSTRAINT [FK_EmailDomains_Tenants_TenantId] FOREIGN KEY ([TenantId]) REFERENCES [Tenants] ([TenantId]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192701_InitialCatalog'
)
BEGIN
    CREATE UNIQUE INDEX [IX_EmailDomains_Domain_TenantId] ON [EmailDomains] ([Domain], [TenantId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192701_InitialCatalog'
)
BEGIN
    CREATE INDEX [IX_EmailDomains_TenantId] ON [EmailDomains] ([TenantId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192701_InitialCatalog'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Tenants_Slug] ON [Tenants] ([Slug]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192701_InitialCatalog'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261122192701_InitialCatalog', N'11.0.0');
END;

COMMIT;
GO

-- Local tenant catalog fixture.
BEGIN TRANSACTION;

IF NOT EXISTS (SELECT 1 FROM dbo.Tenants WHERE TenantId = '10000000-0000-0000-0000-000000000001')
    INSERT dbo.Tenants (TenantId, Slug, DisplayName, Status, IsolationTier, ConnectionReference)
    VALUES ('10000000-0000-0000-0000-000000000001', N'local', N'Local organization', 0, 0, N'Pooled');

IF NOT EXISTS (SELECT 1 FROM dbo.Tenants WHERE TenantId = '10000000-0000-0000-0000-000000000002')
    INSERT dbo.Tenants (TenantId, Slug, DisplayName, Status, IsolationTier, ConnectionReference)
    VALUES ('10000000-0000-0000-0000-000000000002', N'other', N'Other organization', 0, 0, N'Pooled');

IF NOT EXISTS (SELECT 1 FROM dbo.EmailDomains WHERE TenantId = '10000000-0000-0000-0000-000000000001' AND Domain = N'example.test')
    INSERT dbo.EmailDomains (MappingId, TenantId, Domain)
    VALUES (NEWID(), '10000000-0000-0000-0000-000000000001', N'example.test');

COMMIT;
GO

USE [IdentityServer_U1_Test_Pooled_Local];
GO

IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE TABLE [ApiResources] (
        [ResourceId] uniqueidentifier NOT NULL,
        [TenantId] uniqueidentifier NOT NULL,
        [Name] nvarchar(128) NOT NULL,
        [TokenPolicy] nvarchar(32) NOT NULL,
        CONSTRAINT [PK_ApiResources] PRIMARY KEY ([TenantId], [ResourceId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE TABLE [OpenIddictApplications] (
        [Id] uniqueidentifier NOT NULL,
        [TenantId] uniqueidentifier NOT NULL,
        [FirstParty] bit NOT NULL,
        [ApplicationType] nvarchar(50) NULL,
        [ClientId] nvarchar(100) COLLATE Latin1_General_100_BIN2 NULL,
        [ClientSecret] nvarchar(max) NULL,
        [ClientType] nvarchar(50) NULL,
        [ConcurrencyToken] nvarchar(50) NULL,
        [ConsentType] nvarchar(50) NULL,
        [DisplayName] nvarchar(max) NULL,
        [DisplayNames] nvarchar(max) NULL,
        [JsonWebKeySet] nvarchar(max) NULL,
        [Permissions] nvarchar(max) NULL,
        [PostLogoutRedirectUris] nvarchar(max) NULL,
        [Properties] nvarchar(max) NULL,
        [RedirectUris] nvarchar(max) NULL,
        [Requirements] nvarchar(max) NULL,
        [Settings] nvarchar(max) NULL,
        CONSTRAINT [PK_OpenIddictApplications] PRIMARY KEY ([Id]),
        CONSTRAINT [AK_OpenIddictApplications_TenantId_Id] UNIQUE ([TenantId], [Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE TABLE [Users] (
        [TenantId] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [Email] nvarchar(254) NOT NULL,
        [UserName] nvarchar(254) NOT NULL,
        [Status] int NOT NULL,
        [AccountKind] int NOT NULL,
        [CredentialReference] nvarchar(1024) NOT NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([TenantId], [UserId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE TABLE [OpenIddictScopes] (
        [Id] uniqueidentifier NOT NULL,
        [TenantId] uniqueidentifier NOT NULL,
        [Claims] nvarchar(max) NOT NULL,
        [ResourceId] uniqueidentifier NOT NULL,
        [ConcurrencyToken] nvarchar(50) NULL,
        [Description] nvarchar(max) NULL,
        [Descriptions] nvarchar(max) NULL,
        [DisplayName] nvarchar(max) NULL,
        [DisplayNames] nvarchar(max) NULL,
        [Name] nvarchar(200) COLLATE Latin1_General_100_BIN2 NULL,
        [Properties] nvarchar(max) NULL,
        [Resources] nvarchar(max) NULL,
        CONSTRAINT [PK_OpenIddictScopes] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_OpenIddictScopes_ApiResources_TenantId_ResourceId] FOREIGN KEY ([TenantId], [ResourceId]) REFERENCES [ApiResources] ([TenantId], [ResourceId]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE TABLE [AdminRoleGrants] (
        [RoleGrantId] uniqueidentifier NOT NULL,
        [PrincipalId] uniqueidentifier NOT NULL,
        [TenantScope] uniqueidentifier NOT NULL,
        [Role] nvarchar(32) NOT NULL,
        [Permissions] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_AdminRoleGrants] PRIMARY KEY ([RoleGrantId]),
        CONSTRAINT [FK_AdminRoleGrants_Users_TenantScope_PrincipalId] FOREIGN KEY ([TenantScope], [PrincipalId]) REFERENCES [Users] ([TenantId], [UserId]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE TABLE [OpenIddictAuthorizations] (
        [Id] uniqueidentifier NOT NULL,
        [TenantId] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [ApplicationId] uniqueidentifier NULL,
        [ConcurrencyToken] nvarchar(50) NULL,
        [CreationDate] datetime2 NULL,
        [Properties] nvarchar(max) NULL,
        [Scopes] nvarchar(max) NULL,
        [Status] nvarchar(50) NULL,
        [Subject] nvarchar(400) NULL,
        [Type] nvarchar(50) NULL,
        CONSTRAINT [PK_OpenIddictAuthorizations] PRIMARY KEY ([Id]),
        CONSTRAINT [AK_OpenIddictAuthorizations_TenantId_Id] UNIQUE ([TenantId], [Id]),
        CONSTRAINT [FK_OpenIddictAuthorizations_OpenIddictApplications_TenantId_ApplicationId] FOREIGN KEY ([TenantId], [ApplicationId]) REFERENCES [OpenIddictApplications] ([TenantId], [Id]),
        CONSTRAINT [FK_OpenIddictAuthorizations_Users_TenantId_UserId] FOREIGN KEY ([TenantId], [UserId]) REFERENCES [Users] ([TenantId], [UserId]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE TABLE [OpenIddictTokens] (
        [Id] uniqueidentifier NOT NULL,
        [TenantId] uniqueidentifier NOT NULL,
        [ApplicationId] uniqueidentifier NULL,
        [AuthorizationId] uniqueidentifier NULL,
        [ConcurrencyToken] nvarchar(50) NULL,
        [CreationDate] datetime2 NULL,
        [ExpirationDate] datetime2 NULL,
        [Payload] nvarchar(max) NULL,
        [Properties] nvarchar(max) NULL,
        [RedemptionDate] datetime2 NULL,
        [ReferenceId] nvarchar(100) NULL,
        [Status] nvarchar(50) NULL,
        [Subject] nvarchar(400) NULL,
        [Type] nvarchar(150) NULL,
        CONSTRAINT [PK_OpenIddictTokens] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_OpenIddictTokens_OpenIddictApplications_TenantId_ApplicationId] FOREIGN KEY ([TenantId], [ApplicationId]) REFERENCES [OpenIddictApplications] ([TenantId], [Id]),
        CONSTRAINT [FK_OpenIddictTokens_OpenIddictAuthorizations_TenantId_AuthorizationId] FOREIGN KEY ([TenantId], [AuthorizationId]) REFERENCES [OpenIddictAuthorizations] ([TenantId], [Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE UNIQUE INDEX [IX_AdminRoleGrants_TenantScope_PrincipalId_Role] ON [AdminRoleGrants] ([TenantScope], [PrincipalId], [Role]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ApiResources_TenantId_Name] ON [ApiResources] ([TenantId], [Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_OpenIddictApplications_TenantId_ClientId] ON [OpenIddictApplications] ([TenantId], [ClientId]) WHERE [ClientId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE INDEX [IX_OpenIddictAuthorizations_ApplicationId_Status_Subject_Type] ON [OpenIddictAuthorizations] ([ApplicationId], [Status], [Subject], [Type]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE INDEX [IX_OpenIddictAuthorizations_TenantId_ApplicationId] ON [OpenIddictAuthorizations] ([TenantId], [ApplicationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE INDEX [IX_OpenIddictAuthorizations_TenantId_Subject] ON [OpenIddictAuthorizations] ([TenantId], [Subject]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE INDEX [IX_OpenIddictAuthorizations_TenantId_UserId] ON [OpenIddictAuthorizations] ([TenantId], [UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_OpenIddictScopes_TenantId_Name] ON [OpenIddictScopes] ([TenantId], [Name]) WHERE [Name] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE INDEX [IX_OpenIddictScopes_TenantId_ResourceId] ON [OpenIddictScopes] ([TenantId], [ResourceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE INDEX [IX_OpenIddictTokens_ApplicationId_Status_Subject_Type] ON [OpenIddictTokens] ([ApplicationId], [Status], [Subject], [Type]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_OpenIddictTokens_ReferenceId] ON [OpenIddictTokens] ([ReferenceId]) WHERE [ReferenceId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE INDEX [IX_OpenIddictTokens_TenantId_ApplicationId] ON [OpenIddictTokens] ([TenantId], [ApplicationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE INDEX [IX_OpenIddictTokens_TenantId_AuthorizationId] ON [OpenIddictTokens] ([TenantId], [AuthorizationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE INDEX [IX_OpenIddictTokens_TenantId_Subject] ON [OpenIddictTokens] ([TenantId], [Subject]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Users_TenantId_UserName] ON [Users] ([TenantId], [UserName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261122192706_InitialTenant'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261122192706_InitialTenant', N'11.0.0');
END;

COMMIT;
GO

-- Local test account, client registration permission, and API resource.
BEGIN TRANSACTION;

DECLARE @TenantId uniqueidentifier = '10000000-0000-0000-0000-000000000001';
DECLARE @UserId uniqueidentifier = '10000000-0000-0000-0000-000000000003';
DECLARE @ResourceId uniqueidentifier = '10000000-0000-0000-0000-000000000004';

-- ASP.NET Core Identity v3 hash for the documented local-only demo password.
IF NOT EXISTS (SELECT 1 FROM dbo.Users WHERE TenantId = @TenantId AND UserId = @UserId)
    INSERT dbo.Users (TenantId, UserId, Email, UserName, Status, AccountKind, CredentialReference)
    VALUES (@TenantId, @UserId, N'admin@example.test', N'ADMIN@EXAMPLE.TEST', 0, 0,
        N'AQAAAAIAAYagAAAAENAcgbe0+Dr9Mh2AN9cDu/g6mtO7vIsX7ec506LMrslsEOCH7uaNkaPTdn/BVwVgcQ==');

IF NOT EXISTS (SELECT 1 FROM dbo.AdminRoleGrants WHERE TenantScope = @TenantId AND PrincipalId = @UserId AND Role = N'tenant_admin')
    INSERT dbo.AdminRoleGrants (RoleGrantId, PrincipalId, TenantScope, Role, Permissions)
    VALUES (NEWID(), @UserId, @TenantId, N'tenant_admin', N'["client.register"]');

IF NOT EXISTS (SELECT 1 FROM dbo.ApiResources WHERE TenantId = @TenantId AND ResourceId = @ResourceId)
    INSERT dbo.ApiResources (ResourceId, TenantId, Name, TokenPolicy)
    VALUES (@ResourceId, @TenantId, N'sample-api', N'signed');

IF NOT EXISTS (SELECT 1 FROM dbo.OpenIddictScopes WHERE TenantId = @TenantId AND Name = N'sample.read')
    INSERT dbo.OpenIddictScopes (Id, TenantId, Claims, ResourceId, Name, Resources)
    VALUES (NEWID(), @TenantId, N'[]', @ResourceId, N'sample.read', N'["sample-api"]');

COMMIT;
GO
