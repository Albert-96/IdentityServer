namespace IdentityServer.Application.Observability;

public sealed record TelemetryRetention(int RequestAccessDays, int AuditDays, int DiagnosticsDays)
{
    public static TelemetryRetention Create(string? requestAccess, string? audit, string? diagnostics)
    {
        if (!int.TryParse(requestAccess, out var accessDays) || accessDays <= 0 ||
            !int.TryParse(audit, out var auditDays) || auditDays <= 0 ||
            !int.TryParse(diagnostics, out var diagnosticsDays) || diagnosticsDays <= 0)
        {
            throw new InvalidOperationException("Configure positive production retention days for all three telemetry streams.");
        }

        return new(accessDays, auditDays, diagnosticsDays);
    }
}
