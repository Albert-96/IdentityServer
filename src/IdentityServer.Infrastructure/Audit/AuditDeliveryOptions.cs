using Microsoft.Extensions.Configuration;
using Microsoft.Data.SqlClient;

namespace IdentityServer.Infrastructure.Audit;

public sealed record AuditDeliveryOptions(Uri Endpoint, string? BearerToken, int Capacity, string IncidentDirectory)
{
    public string? ConnectionString { get; init; }
    public int? SettledEvidenceRetentionDays { get; init; }

    public static AuditDeliveryOptions? Read(IConfiguration configuration, bool required)
    {
        var settings = configuration.GetSection("IdentityServer:AuditDelivery");
        if (!required && string.IsNullOrWhiteSpace(settings["Endpoint"]))
        {
            return null;
        }

        var connection = settings["ConnectionString"];
        if (!Uri.TryCreate(settings["Endpoint"], UriKind.Absolute, out var endpoint) ||
            !(endpoint.Scheme == Uri.UriSchemeHttps || !required && endpoint.IsLoopback && endpoint.Scheme == Uri.UriSchemeHttp) ||
            !string.IsNullOrEmpty(endpoint.UserInfo) || !string.IsNullOrEmpty(endpoint.Fragment) ||
            !string.IsNullOrEmpty(endpoint.Query) ||
            required && string.IsNullOrWhiteSpace(settings["BearerToken"]) ||
            required && string.IsNullOrWhiteSpace(connection) ||
            !string.IsNullOrWhiteSpace(connection) && new SqlConnectionStringBuilder(connection).InitialCatalog.Length == 0 ||
            !int.TryParse(settings["Capacity"], out var capacity) || capacity is < 1 or > 1_000_000 ||
            settings["IncidentDirectory"] is not { Length: > 0 } directory || !Path.IsPathFullyQualified(directory))
        {
            throw new InvalidOperationException("Configure a valid audit endpoint, bounded capacity and independent incident directory.");
        }

        return new(endpoint, settings["BearerToken"], capacity, directory) { ConnectionString = connection };
    }
}
