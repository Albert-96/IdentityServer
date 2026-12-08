namespace IdentityServer.Domain.Authorization;

public enum OAuthSubjectKind
{
    User,
    Service,
    Support
}

public enum OAuthTokenFormat
{
    Jwt,
    EncryptedJwt,
    Opaque
}

public enum OAuthProofPolicy
{
    Optional,
    Required
}

public sealed record OAuthClientPolicy(
    OAuthProofPolicy Proof,
    IReadOnlySet<string> AllowedAudiences);

public sealed record OAuthResourcePolicy(
    string Audience,
    OAuthTokenFormat Format,
    OAuthProofPolicy Proof,
    IReadOnlySet<string> AllowedScopes);

public enum RefreshPresentation
{
    Current,
    WithinGrace,
    Reused,
    Inactive
}

public sealed record RefreshFamilyState(
    long CurrentGeneration,
    DateTimeOffset SlidingExpiry,
    DateTimeOffset AbsoluteExpiry,
    DateTimeOffset? PreviousGenerationGraceDeadline,
    bool Revoked)
{
    public RefreshPresentation Classify(long generation, DateTimeOffset now)
    {
        if (Revoked || now >= SlidingExpiry || now >= AbsoluteExpiry ||
            generation < 0 || generation > CurrentGeneration)
        {
            return RefreshPresentation.Inactive;
        }

        if (generation == CurrentGeneration)
        {
            return RefreshPresentation.Current;
        }

        return generation == CurrentGeneration - 1 && now < PreviousGenerationGraceDeadline
            ? RefreshPresentation.WithinGrace
            : RefreshPresentation.Reused;
    }
}

public sealed record SigningKeyVersion(
    string KeyId,
    string Algorithm,
    DateTimeOffset PublishedAt,
    DateTimeOffset? ActivatedAt,
    DateTimeOffset? RetireAfter)
{
    public bool CanSign(DateTimeOffset now) =>
        PublishedAt <= now && ActivatedAt is { } active && active >= PublishedAt && active <= now &&
        RetireAfter is null;

    public bool CanVerify(DateTimeOffset now) =>
        PublishedAt <= now && (RetireAfter is null || now < RetireAfter);
}
