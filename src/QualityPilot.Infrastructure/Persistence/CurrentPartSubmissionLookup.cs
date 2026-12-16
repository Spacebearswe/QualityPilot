using Microsoft.EntityFrameworkCore;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Reads the current approval submission for a saved part.</summary>
public sealed class CurrentPartSubmissionLookup(ApplicationDbContext db)
{
    /// <summary>Finds a part and its current submission, if one exists.</summary>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="cancellationToken">Cancels the database query.</param>
    /// <returns>Null for a missing part; otherwise the part and its optional current submission.</returns>
    public async Task<CurrentPartSubmission?> GetAsync(int partId, CancellationToken cancellationToken)
    {
        return await (from part in db.ProductParts.AsNoTracking()
                      where part.Id == partId
                      join submission in db.ApprovalSequences.AsNoTracking().Where(item => item.IsCurrent)
                          on part.Id equals submission.PartId into current
                      from submission in current.DefaultIfEmpty()
                      select new CurrentPartSubmission(part.Id, submission))
            .SingleOrDefaultAsync(cancellationToken);
    }
}

/// <summary>A saved part and its current submission, if any.</summary>
/// <param name="PartId">The saved part identifier.</param>
/// <param name="Submission">The current submission, or null when none exists.</param>
public sealed record CurrentPartSubmission(int PartId, StoredApprovalSequence? Submission);
