namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Retains a cancellation fence independently of the live part.</summary>
public sealed class PartCorrectionCancellation
{
    private PartCorrectionCancellation() { }

    internal PartCorrectionCancellation(Guid id, int partId, string fingerprint, DateTime cancelledAt)
    {
        Id = id;
        PartId = partId;
        RequestFingerprint = fingerprint;
        CancelledAt = cancelledAt;
    }

    /// <summary>The caller-generated operation identifier.</summary>
    public Guid Id { get; private set; }
    /// <summary>The intended part identifier.</summary>
    public int PartId { get; private set; }
    /// <summary>Fingerprint binding the fence to the request and administrator.</summary>
    public string RequestFingerprint { get; private set; } = string.Empty;
    /// <summary>The UTC time the fence was recorded.</summary>
    public DateTime CancelledAt { get; private set; }
}
