using QualityPilot.Application.ProductParts;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>A saved draft and the submitted snapshot on which it is based.</summary>
/// <remarks>Baseline attachments and new draft additions are separate collections.</remarks>
public sealed class PartDraftView
{
    private readonly byte[] rowVersion;

    internal PartDraftView(StoredPartDraft draft, bool isCurrentSubmission, StoredPartSnapshot baseline,
        List<StoredDraftAttachment> additions, List<StoredDraftAttachmentRemoval> removals)
    {
        PartId = draft.PartId;
        SubmissionId = draft.SubmissionId;
        Details = new ProductPartDetails(draft.Name, draft.Description, draft.Manufacturer, draft.Designation, draft.ApplicationDate);
        rowVersion = draft.RowVersion.ToArray();
        IsCurrentSubmission = isCurrentSubmission;
        Baseline = baseline;
        AddedAttachments = additions.AsReadOnly();
        RemovedAttachments = removals.AsReadOnly();
        var excluded = removals.Select(item => (item.Kind, item.SourceId)).ToHashSet();
        RetainedAttachments = baseline.Attachments
            .Where(item => !excluded.Contains((item.Kind, item.SourceId)))
            .ToList().AsReadOnly();
    }

    /// <summary>The part whose draft was saved.</summary>
    public int PartId { get; }
    /// <summary>The submission from which the draft was created.</summary>
    public Guid SubmissionId { get; }
    /// <summary>The saved draft metadata.</summary>
    public ProductPartDetails Details { get; }
    /// <summary>Returns a copy of the metadata draft's SQL concurrency token.</summary>
    public byte[] RowVersion => rowVersion.ToArray();
    /// <summary>Whether the draft's submission was current when the view was read.</summary>
    public bool IsCurrentSubmission { get; }
    /// <summary>The unchanged submitted metadata and attachment baseline.</summary>
    public StoredPartSnapshot Baseline { get; }
    /// <summary>Attachments added to this draft, separate from the baseline.</summary>
    public IReadOnlyCollection<StoredDraftAttachment> AddedAttachments { get; }
    /// <summary>Submitted attachments retained in the draft; draft additions are listed separately.</summary>
    public IReadOnlyCollection<StoredSnapshotAttachment> RetainedAttachments { get; }
    /// <summary>Baseline attachments excluded from this draft; the submitted copies remain intact.</summary>
    public IReadOnlyCollection<StoredDraftAttachmentRemoval> RemovedAttachments { get; }
}
