using Microsoft.EntityFrameworkCore;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

internal static class PartSnapshotVerifier
{
    internal static async Task<bool> MatchesAsync(ApplicationDbContext db, int partId, Guid submissionId,
        ProductPart part, CancellationToken cancellationToken, AuditedCorrectionVerification? corrections = null)
    {
        var previous = await db.PartSubmissionSnapshots.AsNoTracking().Include(item => item.Attachments)
            .SingleOrDefaultAsync(item => item.Id == submissionId && item.PartId == partId, cancellationToken);
        if (previous is null) return false;
        var documents = await db.Documents.AsNoTracking().Include(item => item.Blob)
            .Where(item => item.PartId == partId).ToListAsync(cancellationToken);
        var pictures = await db.Pictures.AsNoTracking().Include(item => item.Blob)
            .Where(item => item.PartId == partId).ToListAsync(cancellationToken);
        if (documents.Any(item => item.Blob is null) || pictures.Any(item => item.Blob is null)) return false;
        var live = new StoredPartSnapshot(submissionId, part, documents, pictures, DateTime.UtcNow);
        return await MatchesAcceptedContentAsync(db, previous, live, corrections, cancellationToken);
    }

    internal static async Task<(List<Document> Documents, List<Picture> Pictures)> VerifyAsync(
        ApplicationDbContext db, int partId, Guid submissionId, ProductPart part, DateTime capturedAt, CancellationToken cancellationToken,
        AuditedCorrectionVerification? corrections = null)
    {
        var previous = await db.PartSubmissionSnapshots.AsNoTracking().Include(item => item.Attachments)
            .SingleOrDefaultAsync(item => item.Id == submissionId && item.PartId == partId, cancellationToken)
            ?? throw new InvalidOperationException("The current submission snapshot is missing.");
        var documents = await db.Documents.AsNoTracking().Include(item => item.Blob)
            .Where(item => item.PartId == partId).ToListAsync(cancellationToken);
        var pictures = await db.Pictures.AsNoTracking().Include(item => item.Blob)
            .Where(item => item.PartId == partId).ToListAsync(cancellationToken);
        var live = new StoredPartSnapshot(submissionId, part, documents, pictures, capturedAt);
        if (!await MatchesAcceptedContentAsync(db, previous, live, corrections, cancellationToken))
        {
            throw new InvalidOperationException("The current part or attachments differ from the accepted content; reconcile them before continuing.");
        }
        return (documents, pictures);
    }

    private static async Task<bool> MatchesAcceptedContentAsync(ApplicationDbContext db, StoredPartSnapshot previous,
        StoredPartSnapshot live, AuditedCorrectionVerification? corrections, CancellationToken cancellationToken)
    {
        if (corrections?.IsEnabled != true)
        {
            return previous.HasSameContent(live);
        }

        var latest = await db.PartMetadataCorrections.AsNoTracking()
            .Where(item => item.PartId == previous.PartId && item.SubmissionId == previous.Id)
            .OrderByDescending(item => item.AuditOrder)
            .Select(item => item.AfterToken)
            .FirstOrDefaultAsync(cancellationToken);
        return latest is null
            ? previous.HasSameContent(live)
            : string.Equals(latest, live.GetContentToken(), StringComparison.Ordinal);
    }
}
