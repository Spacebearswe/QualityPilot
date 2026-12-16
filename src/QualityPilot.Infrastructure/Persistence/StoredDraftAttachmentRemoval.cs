namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Marks one submitted attachment as excluded from a draft.</summary>
public sealed class StoredDraftAttachmentRemoval
{
    private StoredDraftAttachmentRemoval() { }

    internal StoredDraftAttachmentRemoval(int partId, Guid submissionId, string kind, int sourceId)
    {
        PartId = partId;
        SubmissionId = submissionId;
        Kind = kind;
        SourceId = sourceId;
    }

    /// <summary>The draft part identifier.</summary>
    public int PartId { get; private set; }
    /// <summary>The submission containing the original attachment.</summary>
    public Guid SubmissionId { get; private set; }
    /// <summary>Document or Picture.</summary>
    public string Kind { get; private set; } = string.Empty;
    /// <summary>The original attachment identifier within its kind.</summary>
    public int SourceId { get; private set; }
}
