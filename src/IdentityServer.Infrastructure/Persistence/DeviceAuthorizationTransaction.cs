using IdentityServer.Domain.Authorization;
using Microsoft.EntityFrameworkCore;

namespace IdentityServer.Infrastructure.Persistence;

public sealed class DeviceAuthorizationTransaction
{
    public Guid TenantId { get; set; }
    public Guid TransactionId { get; set; }
    public string ClientId { get; set; } = "";
    public string UserCode { get; set; } = "";
    public string[] Scope { get; set; } = [];
    public string? Audience { get; set; }
    public string? ProofBinding { get; set; }
    public DeviceAuthorizationStatus Status { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset NextPollAt { get; set; }
    public int PollIntervalSeconds { get; set; }
    public Guid? UserId { get; set; }
    public Guid? SessionId { get; set; }
    public byte[] Version { get; set; } = [];

    public DeviceAuthorizationState ReadState() => new(
        TenantId, ClientId, ExpiresAt, NextPollAt, TimeSpan.FromSeconds(PollIntervalSeconds), Status,
        UserId, SessionId);

    public void Apply(DeviceAuthorizationState state)
    {
        Status = state.Status;
        UserId = state.UserId;
        SessionId = state.SessionId;
        NextPollAt = state.NextPollAt;
        PollIntervalSeconds = checked((int)state.PollInterval.TotalSeconds);
    }
}

public sealed partial class TenantDbContext
{
    public DbSet<DeviceAuthorizationTransaction> DeviceAuthorizations => Set<DeviceAuthorizationTransaction>();

    private void ConfigureDeviceAuthorizationModel(ModelBuilder model)
    {
        var transactions = model.Entity<DeviceAuthorizationTransaction>();
        transactions.HasKey(transaction => new { transaction.TenantId, transaction.TransactionId });
        transactions.Property(transaction => transaction.ClientId).HasMaxLength(100).UseCollation("Latin1_General_100_BIN2");
        transactions.Property(transaction => transaction.UserCode).HasMaxLength(64).IsUnicode(false);
        transactions.Property(transaction => transaction.Audience).HasMaxLength(128);
        transactions.Property(transaction => transaction.ProofBinding).HasMaxLength(43);
        transactions.Property(transaction => transaction.Version).IsRowVersion();
        transactions.HasIndex(transaction => new { transaction.TenantId, transaction.UserCode }).IsUnique();
        transactions.HasIndex(transaction => new { transaction.TenantId, transaction.UserId });
        transactions.HasIndex(transaction => new { transaction.TenantId, transaction.ExpiresAt });
        transactions.HasQueryFilter(transaction => transaction.TenantId == CurrentTenantId);
    }
}
