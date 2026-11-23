using System.Diagnostics;
using IdentityServer.Application.Audit;
using IdentityServer.Domain.Audit;

namespace IdentityServer.U1.Tests;

public sealed class AuditEventTests
{
    [Fact]
    public async Task SuccessfulAuthenticationContainsOpaqueActorAndTenant()
    {
        var entry = Authentication();
        var sink = new RecordingSink();
        Assert.Equal(AuditSubmission.Accepted, await new AuditSubmissionService(sink).SubmitAsync(entry, default));
        Assert.Equal(entry, sink.LastSubmitted);
    }

    [Fact]
    public async Task UnknownIdentityOmitsActorAndRetainsApprovedReason()
    {
        var entry = Authentication() with { ActorUserId = null, Outcome = AuditOutcome.Denied, SafeReasonCode = AuditReason.InvalidCredentials };
        var sink = new RecordingSink();
        Assert.Equal(AuditSubmission.Accepted, await new AuditSubmissionService(sink).SubmitAsync(entry, default));
        Assert.Null(sink.LastSubmitted!.ActorUserId);
    }

    [Fact]
    public async Task RegistrationRequiresApprovedActionAndObject()
    {
        var entry = Authentication() with { EventType = AuditEventType.ClientRegistration, AuthMethod = null,
            CrudAction = AuditAction.Create, ObjectType = AuditObjectType.Client, ObjectId = Guid.NewGuid() };
        var service = new AuditSubmissionService(new RecordingSink());
        Assert.Equal(AuditSubmission.Accepted, await service.SubmitAsync(entry, default));
        Assert.Equal(AuditSubmission.InvalidEvent, await service.SubmitAsync(entry with { CrudAction = null }, default));
    }

    [Fact]
    public async Task RawInputIsRejectedAtAuditBoundary()
    {
        var sink = new RecordingSink();
        Assert.Equal(AuditSubmission.InvalidEvent,
            await new AuditSubmissionService(sink).SubmitAsync(Authentication() with { TraceId = "user@example.test" }, default));
        Assert.Null(sink.LastSubmitted);
    }

    [Fact]
    public async Task DeliveryFailurePreservesStableRecoveryIdentity()
    {
        var entry = Authentication();
        var sink = new RecordingSink(AuditSubmission.RetryableFailure);
        Assert.Equal(AuditSubmission.RetryableFailure, await new AuditSubmissionService(sink).SubmitAsync(entry, default));
        Assert.Equal(entry.EventId, sink.LastSubmitted!.EventId);
    }

    private static AuditEvent Authentication() =>
        new(Guid.NewGuid(), AuditScope.Tenant, AuditEventType.Authentication, AuditOutcome.Succeeded,
            DateTimeOffset.UtcNow, ActivityTraceId.CreateRandom().ToString(), Guid.NewGuid(), Guid.NewGuid(),
            null, AuthenticationMethod.Password, null, null, null);

    private sealed class RecordingSink(AuditSubmission response = AuditSubmission.Accepted) : IAuditSink
    {
        public AuditEvent? LastSubmitted { get; private set; }

        public ValueTask<AuditSubmission> SubmitAsync(AuditEvent auditEvent, CancellationToken cancellationToken)
        {
            LastSubmitted = auditEvent;
            return ValueTask.FromResult(response);
        }
    }
}
