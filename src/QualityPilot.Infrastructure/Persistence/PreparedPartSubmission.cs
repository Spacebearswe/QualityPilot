using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Prepares a submission's retained records for a single persistence operation.</summary>
public sealed class PreparedPartSubmission
{
    /// <summary>Captures part data, a new approval sequence and authenticated submission audit.</summary>
    /// <remarks>The caller must read the part and all attachments in a concurrency-safe transaction and save all records together.</remarks>
    public PreparedPartSubmission(Guid id, ProductPart part, IEnumerable<Document> documents, IEnumerable<Picture> pictures,
        IEnumerable<ApprovalStepDefinition> steps, ApprovalActor actor, DateTime occurredAt, string? reason)
    {
        ArgumentNullException.ThrowIfNull(part);
        var sequence = new ApprovalSequence(steps);
        Audit = new PartSubmissionAudit(id, part.Id, actor, occurredAt, reason);
        Snapshot = new StoredPartSnapshot(id, part, documents, pictures, occurredAt);
        Sequence = new StoredApprovalSequence(id, part.Id, sequence);
    }

    /// <summary>The captured pending approval sequence.</summary>
    public StoredApprovalSequence Sequence { get; }
    /// <summary>The captured part and independent copies of its files.</summary>
    public StoredPartSnapshot Snapshot { get; }
    /// <summary>The authenticated submission event.</summary>
    public PartSubmissionAudit Audit { get; }

    /// <summary>Adds all records to the supplied unit of work without saving them.</summary>
    public void AddTo(ApplicationDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        db.ApprovalSequences.Add(Sequence);
        db.PartSubmissionSnapshots.Add(Snapshot);
        db.PartSubmissionAudits.Add(Audit);
    }
}
