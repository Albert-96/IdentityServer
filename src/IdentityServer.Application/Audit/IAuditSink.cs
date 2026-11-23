using IdentityServer.Domain.Audit;

namespace IdentityServer.Application.Audit;

public enum AuditSubmission { Accepted, RetryableFailure, InvalidEvent }

public interface IAuditSink
{
    ValueTask<AuditSubmission> SubmitAsync(AuditEvent auditEvent, CancellationToken cancellationToken);
}
