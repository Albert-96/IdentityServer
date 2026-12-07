using System.Text.Json;
using IdentityServer.Application.Audit;
using IdentityServer.Domain.Audit;

namespace IdentityServer.U2.Tests;

public sealed class AccountAuditTests
{
    [Theory]
    [InlineData(AuthenticationMethod.Password)]
    [InlineData(AuthenticationMethod.Passkey)]
    [InlineData(AuthenticationMethod.Federation)]
    public async Task AuthenticationDenialsOmitUnknownActorsAndKeepStableIdentity(AuthenticationMethod method)
    {
        var sink = new FixtureSink();
        var audit = new AccountAudit(new(sink), new PolicyClock());
        var context = new AccountAuditContext(Guid.NewGuid(), null, Guid.NewGuid(), new string('a', 32));
        Assert.Equal(AuditSubmission.Accepted,
            await audit.AuthenticationAsync(context, method, AuditOutcome.Denied, AuditReason.InvalidCredentials, default));
        Assert.Equal(AuditSubmission.Accepted,
            await audit.AuthenticationAsync(context, method, AuditOutcome.Denied, AuditReason.InvalidCredentials, default));
        Assert.Equal(sink.Events[0].EventId, sink.Events[1].EventId);
        Assert.Equal(context.TraceId, sink.Events[0].TraceId);
        Assert.Null(sink.Events[0].ActorUserId);
        Assert.DoesNotContain("Email", JsonSerializer.Serialize(sink.Events[0]), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(AuditEventType.TokenRevocation, AuditObjectType.Session, AuditSubmission.Accepted)]
    [InlineData(AuditEventType.FactorChanged, AuditObjectType.Client, AuditSubmission.InvalidEvent)]
    public async Task OnlyApprovedAccountMutationCombinationsAreEmitted(AuditEventType type, AuditObjectType subject,
        AuditSubmission expected)
    {
        var sink = new FixtureSink();
        var audit = new AccountAudit(new(sink), new PolicyClock());
        var context = new AccountAuditContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new string('b', 32));
        Assert.Equal(expected, await audit.MutationAsync(context, type, AuditAction.Revoke, subject, Guid.NewGuid(),
            AuditOutcome.Succeeded, default));
        Assert.Equal(expected == AuditSubmission.Accepted ? 1 : 0, sink.Events.Count);
    }

    [Fact]
    public async Task DeliveryFailureIsReturnedWithTheSameLogicalEventId()
    {
        var sink = new FixtureSink { Result = AuditSubmission.RetryableFailure };
        var audit = new AccountAudit(new(sink), new PolicyClock());
        var context = new AccountAuditContext(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), new string('a', 32));
        Assert.Equal(AuditSubmission.RetryableFailure,
            await audit.AuthenticationAsync(context, AuthenticationMethod.Totp, AuditOutcome.Succeeded, null, default));
        sink.Result = AuditSubmission.Accepted;
        await audit.AuthenticationAsync(context, AuthenticationMethod.Totp, AuditOutcome.Succeeded, null, default);
        Assert.Equal(sink.Events[0].EventId, sink.Events[1].EventId);
    }

    private sealed class FixtureSink : IAuditSink
    {
        public List<AuditEvent> Events { get; } = [];
        public AuditSubmission Result { get; set; } = AuditSubmission.Accepted;

        public ValueTask<AuditSubmission> SubmitAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
        {
            Events.Add(auditEvent);
            return ValueTask.FromResult(Result);
        }
    }
}
