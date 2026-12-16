using QualityPilot.Application.Approvals;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>A retained result or cancellation tombstone for a part creation request.</summary>
public sealed class StoredPartCreationRequest
{
    private StoredPartCreationRequest() { }

    internal StoredPartCreationRequest(Guid id, int productId, ApprovalActor actor, string fingerprint, string? snapshot)
    {
        Id = id;
        ProductId = productId;
        UserId = actor.UserId;
        IdentityProvider = actor.IdentityProvider;
        Fingerprint = fingerprint;
        SnapshotJson = snapshot;
    }

    /// <summary>The caller-generated request identifier.</summary>
    public Guid Id { get; private set; }
    /// <summary>The original product identifier.</summary>
    public int ProductId { get; private set; }
    /// <summary>The owner's user identifier.</summary>
    public string UserId { get; private set; } = string.Empty;
    /// <summary>The owner's identity provider.</summary>
    public string IdentityProvider { get; private set; } = string.Empty;
    /// <summary>The versioned fingerprint of the normalized create payload.</summary>
    public string Fingerprint { get; private set; } = string.Empty;
    /// <summary>The original creation snapshot, or null for a cancellation tombstone.</summary>
    public string? SnapshotJson { get; private set; }
}
