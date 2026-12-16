using QualityPilot.Application.Approvals;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Retains the outcome and audit evidence for a copy-and-relink correction.</summary>
public sealed class PartCorrectionCopyOperation
{
    private PartCorrectionCopyOperation() { }

    internal PartCorrectionCopyOperation(Guid id, int sourcePartId, int productId, int copyPartId,
        ApprovalActor actor, DateTime occurredAt, string reason, string requestFingerprint,
        string beforeJson, string afterJson, string sourceProductIdsJson, string sourceContentToken, string copyContentToken)
    {
        Id = id;
        SourcePartId = sourcePartId;
        ProductId = productId;
        CopyPartId = copyPartId;
        UserId = actor.UserId;
        IdentityProvider = actor.IdentityProvider;
        UserDetails = actor.UserDetails;
        OccurredAt = occurredAt;
        Reason = reason;
        RequestFingerprint = requestFingerprint;
        BeforeJson = beforeJson;
        AfterJson = afterJson;
        SourceProductIdsJson = sourceProductIdsJson;
        SourceContentToken = sourceContentToken;
        CopyContentToken = copyContentToken;
    }

    /// <summary>The caller-generated idempotency key.</summary>
    public Guid Id { get; private set; }
    /// <summary>Database-assigned commit order for bounded audit pagination.</summary>
    public long AuditOrder { get; private set; }
    /// <summary>The source part that remains linked to other products.</summary>
    public int SourcePartId { get; private set; }
    /// <summary>The product moved to the corrected copy.</summary>
    public int ProductId { get; private set; }
    /// <summary>The new unsubmitted part identifier.</summary>
    public int CopyPartId { get; private set; }
    /// <summary>The authenticated administrator identifier.</summary>
    public string UserId { get; private set; } = string.Empty;
    /// <summary>The administrator's identity provider.</summary>
    public string IdentityProvider { get; private set; } = string.Empty;
    /// <summary>The administrator's display name.</summary>
    public string UserDetails { get; private set; } = string.Empty;
    /// <summary>The UTC time the operation committed.</summary>
    public DateTime OccurredAt { get; private set; }
    /// <summary>The administrator's required explanation.</summary>
    public string Reason { get; private set; } = string.Empty;
    /// <summary>Fingerprint binding the operation key to its request and actor.</summary>
    public string RequestFingerprint { get; private set; } = string.Empty;
    /// <summary>Source metadata before the operation as JSON.</summary>
    public string BeforeJson { get; private set; } = string.Empty;
    /// <summary>Corrected copy metadata as JSON.</summary>
    public string AfterJson { get; private set; } = string.Empty;
    /// <summary>All source product IDs at the time of confirmation.</summary>
    public string SourceProductIdsJson { get; private set; } = string.Empty;
    /// <summary>Content token of the unchanged source at the time of the operation.</summary>
    public string SourceContentToken { get; private set; } = string.Empty;
    /// <summary>Content token of the copied part and its copied attachments.</summary>
    public string CopyContentToken { get; private set; } = string.Empty;
}
