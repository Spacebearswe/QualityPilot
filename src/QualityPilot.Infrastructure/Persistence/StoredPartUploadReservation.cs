using QualityPilot.Application.Approvals;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>A durable reservation for an intended part attachment upload.</summary>
/// <remarks>A cancelled reservation is retained so a delayed reservation request cannot reactivate it.</remarks>
public sealed class StoredPartUploadReservation
{
    private StoredPartUploadReservation() { }

    internal StoredPartUploadReservation(Guid id, int partId, string kind, ApprovalActor actor, bool cancelled)
    {
        Id = id;
        PartId = partId;
        Kind = kind;
        UserId = actor.UserId;
        IdentityProvider = actor.IdentityProvider;
        IsCancelled = cancelled;
    }

    /// <summary>The caller-generated upload identifier.</summary>
    public Guid Id { get; private set; }
    /// <summary>The part the upload is intended for.</summary>
    public int PartId { get; private set; }
    /// <summary>The intended attachment kind.</summary>
    public string Kind { get; private set; } = string.Empty;
    /// <summary>The authenticated owner identifier.</summary>
    public string UserId { get; private set; } = string.Empty;
    /// <summary>The owner's identity provider.</summary>
    public string IdentityProvider { get; private set; } = string.Empty;
    /// <summary>Whether the reservation has been permanently cancelled.</summary>
    public bool IsCancelled { get; private set; }
    /// <summary>The created attachment identifier, or null until completion.</summary>
    public int? AttachmentId { get; private set; }
    /// <summary>The versioned fingerprint of the completed upload, used to identify retries.</summary>
    public string? ContentFingerprint { get; private set; }

    internal void Cancel()
    {
        if (AttachmentId is not null) throw new InvalidOperationException("A completed upload cannot be cancelled.");
        IsCancelled = true;
    }

    internal void Complete(int attachmentId, string fingerprint)
    {
        if (IsCancelled || AttachmentId is not null || attachmentId <= 0 || string.IsNullOrEmpty(fingerprint))
            throw new InvalidOperationException("The upload reservation cannot be completed.");
        AttachmentId = attachmentId;
        ContentFingerprint = fingerprint;
    }
}
