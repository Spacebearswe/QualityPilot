using QualityPilot.Application.Approvals;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Retains an administrator's metadata correction and its approved-content exception.</summary>
public sealed class PartMetadataCorrection
{
    private PartMetadataCorrection() { }

    internal PartMetadataCorrection(Guid id, int partId, Guid? submissionId, ApprovalActor actor, DateTime occurredAt,
        string reason, string requestFingerprint, string beforeJson, string afterJson, string productIdsJson,
        string beforeToken, string afterToken)
    {
        Id = id;
        PartId = partId;
        SubmissionId = submissionId;
        UserId = actor.UserId;
        IdentityProvider = actor.IdentityProvider;
        UserDetails = actor.UserDetails;
        OccurredAt = occurredAt;
        Reason = reason;
        RequestFingerprint = requestFingerprint;
        BeforeJson = beforeJson;
        AfterJson = afterJson;
        ProductIdsJson = productIdsJson;
        BeforeToken = beforeToken;
        AfterToken = afterToken;
    }

    /// <summary>Caller-provided operation identifier, retained for safe retries.</summary>
    public Guid Id { get; private set; }
    /// <summary>Database-generated order of committed correction records.</summary>
    public long AuditOrder { get; private set; }
    /// <summary>The corrected part identifier.</summary>
    public int PartId { get; private set; }
    /// <summary>The unchanged current submission, when one exists.</summary>
    public Guid? SubmissionId { get; private set; }
    /// <summary>The authenticated administrator identifier.</summary>
    public string UserId { get; private set; } = string.Empty;
    /// <summary>The administrator's identity provider.</summary>
    public string IdentityProvider { get; private set; } = string.Empty;
    /// <summary>The administrator's display name.</summary>
    public string UserDetails { get; private set; } = string.Empty;
    /// <summary>The correction time in UTC.</summary>
    public DateTime OccurredAt { get; private set; }
    /// <summary>The administrator's required explanation.</summary>
    public string Reason { get; private set; } = string.Empty;
    /// <summary>Fingerprint binding the operation identifier to its request.</summary>
    public string RequestFingerprint { get; private set; } = string.Empty;
    /// <summary>Metadata before the correction, serialized as JSON.</summary>
    public string BeforeJson { get; private set; } = string.Empty;
    /// <summary>Metadata after the correction, serialized as JSON.</summary>
    public string AfterJson { get; private set; } = string.Empty;
    /// <summary>Product identifiers affected by the shared part correction.</summary>
    public string ProductIdsJson { get; private set; } = string.Empty;
    /// <summary>Content token before the correction.</summary>
    public string BeforeToken { get; private set; } = string.Empty;
    /// <summary>Content token after the correction.</summary>
    public string AfterToken { get; private set; } = string.Empty;
}
