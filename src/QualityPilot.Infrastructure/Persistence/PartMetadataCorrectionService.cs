using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Applies an audited administrator metadata exception to an existing part.</summary>
/// <remarks>Do not expose until every workflow consumer recognizes audited corrections, the migration is applied and legacy bypasses are secured.</remarks>
public sealed class PartMetadataCorrectionService(DbContextOptions<ApplicationDbContext> options, TimeProvider timeProvider)
{
    /// <summary>Corrects a shared part, atomically recording its previous and new metadata.</summary>
    /// <param name="operationId">Stable caller-generated identifier for safe retries.</param>
    /// <param name="partId">The part being corrected.</param>
    /// <param name="details">The desired metadata.</param>
    /// <param name="expectedContentToken">The content token read before editing.</param>
    /// <param name="expectedSubmissionId">The current submission identifier, or null when unsubmitted.</param>
    /// <param name="expectedRowVersion">The current submission rowversion, or null when unsubmitted.</param>
    /// <param name="expectedProductIds">The exact products the administrator agreed to affect.</param>
    /// <param name="actor">The administrator's trusted identity.</param>
    /// <param name="roles">The administrator's trusted roles.</param>
    /// <param name="reason">A required correction reason.</param>
    /// <param name="cancellationToken">Cancels the database operation.</param>
    /// <returns>The identifier of the committed correction, including on an identical retry.</returns>
    public async Task<Guid> CorrectAsync(Guid operationId, int partId, ProductPartDetails details, string expectedContentToken,
        Guid? expectedSubmissionId, byte[]? expectedRowVersion, IReadOnlyCollection<int> expectedProductIds,
        ApprovalActor actor, IEnumerable<string> roles, string reason, CancellationToken cancellationToken) =>
        await ChangeAsync(operationId, partId, details, expectedContentToken, expectedSubmissionId, expectedRowVersion,
            expectedProductIds, actor, roles, reason, false, cancellationToken)
        ?? throw new PartCorrectionConflictException("The correction operation was cancelled.");

    /// <summary>Fences a matching operation or reports that it already committed.</summary>
    /// <param name="operationId">The original caller-generated identifier.</param>
    /// <param name="partId">The intended part.</param>
    /// <param name="details">The original desired metadata.</param>
    /// <param name="expectedContentToken">The original content token.</param>
    /// <param name="expectedSubmissionId">The original submission identifier.</param>
    /// <param name="expectedRowVersion">The original submission rowversion.</param>
    /// <param name="expectedProductIds">The original affected products.</param>
    /// <param name="actor">The original authenticated administrator.</param>
    /// <param name="roles">The administrator's current roles.</param>
    /// <param name="reason">The original reason.</param>
    /// <param name="cancellationToken">Cancels the database operation.</param>
    /// <returns>True when the correction committed; false when it is fenced.</returns>
    public async Task<bool> CancelAsync(Guid operationId, int partId, ProductPartDetails details, string expectedContentToken,
        Guid? expectedSubmissionId, byte[]? expectedRowVersion, IReadOnlyCollection<int> expectedProductIds,
        ApprovalActor actor, IEnumerable<string> roles, string reason, CancellationToken cancellationToken) =>
        await ChangeAsync(operationId, partId, details, expectedContentToken, expectedSubmissionId, expectedRowVersion,
            expectedProductIds, actor, roles, reason, true, cancellationToken) is not null;

    private async Task<Guid?> ChangeAsync(Guid operationId, int partId, ProductPartDetails details, string expectedContentToken,
        Guid? expectedSubmissionId, byte[]? expectedRowVersion, IReadOnlyCollection<int> expectedProductIds,
        ApprovalActor actor, IEnumerable<string> roles, string reason, bool cancel, CancellationToken cancellationToken)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An operation identifier is required.", nameof(operationId));
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        ProductPartService.Validate(details);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(expectedProductIds);
        if (!roles.Contains("admin", StringComparer.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Only administrators can correct part metadata.");
        if (string.IsNullOrWhiteSpace(actor.UserId) || actor.UserId.Length > 200 ||
            string.IsNullOrWhiteSpace(actor.IdentityProvider) || actor.IdentityProvider.Length > 100 ||
            string.IsNullOrWhiteSpace(actor.UserDetails) || actor.UserDetails.Length > 200)
            throw new ArgumentException("A valid authenticated administrator is required.", nameof(actor));
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 2000)
            throw new ArgumentException("A correction reason of at most 2000 characters is required.", nameof(reason));
        if (string.IsNullOrWhiteSpace(expectedContentToken) || expectedContentToken.Length != 67)
            throw new ArgumentException("A valid content token is required.", nameof(expectedContentToken));
        if (expectedSubmissionId == Guid.Empty || (expectedSubmissionId is null) != (expectedRowVersion is null) ||
            (expectedRowVersion is not null && expectedRowVersion.Length != 8))
            throw new ArgumentException("The submission identifier and rowversion must be supplied together.");
        var productIds = expectedProductIds.Order().ToArray();
        if (productIds.Any(id => id <= 0) || productIds.Distinct().Count() != productIds.Length)
            throw new ArgumentException("Product identifiers must be positive and unique.", nameof(expectedProductIds));
        var normalized = details with
        {
            Description = details.Description?.Trim() ?? string.Empty,
            Manufacturer = details.Manufacturer?.Trim() ?? string.Empty,
            Designation = details.Designation?.Trim() ?? string.Empty
        };
        var request = JsonSerializer.Serialize(new { partId, normalized, expectedContentToken, expectedSubmissionId,
            expectedRowVersion, productIds, actor.UserId, actor.IdentityProvider, actor.UserDetails, reason });
        var fingerprint = "v1:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request)));
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            if (!db.Database.IsSqlServer()) throw new InvalidOperationException("Part corrections require SQL Server.");
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var existing = (await db.PartMetadataCorrections.FromSqlInterpolated($"SELECT * FROM [PartMetadataCorrections] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {operationId}")
                .ToListAsync(cancellationToken)).SingleOrDefault();
            if (existing is not null)
            {
                if (!string.Equals(existing.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                    throw new PartCorrectionConflictException("The correction identifier belongs to another request.");
                await transaction.CommitAsync(cancellationToken);
                return (Guid?)existing.Id;
            }
            // Every write and cancellation locks the same audit key range before checking the fence.
            var fence = await db.PartCorrectionCancellations.SingleOrDefaultAsync(item => item.Id == operationId, cancellationToken);
            if (fence is not null)
            {
                if (!string.Equals(fence.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                    throw new PartCorrectionConflictException("The correction identifier belongs to another request.");
                await transaction.CommitAsync(cancellationToken);
                return (Guid?)null;
            }
            var copyOperation = (await db.PartCorrectionCopyOperations
                .FromSqlInterpolated($"SELECT * FROM [PartCorrectionCopyOperations] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {operationId}")
                .ToListAsync(cancellationToken)).SingleOrDefault();
            if (copyOperation is not null)
                throw new PartCorrectionConflictException("The operation identifier is already used by a part copy.");
            if (cancel)
            {
                db.PartCorrectionCancellations.Add(new PartCorrectionCancellation(operationId, partId, fingerprint, timeProvider.GetUtcNow().UtcDateTime));
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return (Guid?)null;
            }
            var part = await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            db.ProductParts.Attach(part);
            await db.Entry(part).Collection(item => item.Products).LoadAsync(cancellationToken);
            if (!part.Products.Select(item => item.Id).Order().SequenceEqual(productIds))
                throw new DbUpdateConcurrencyException("Linked products changed. Reload and confirm which products will be affected.");
            if (await db.PartUploadReservations.AnyAsync(item => item.PartId == partId && !item.IsCancelled && item.AttachmentId == null, cancellationToken))
                throw new PartCorrectionConflictException("Resolve pending uploads before correcting this part.");
            if (await db.PartDrafts.AnyAsync(item => item.PartId == partId, cancellationToken) ||
                await db.PartChangeRequests.AnyAsync(item => item.PartId == partId && (item.Status == "Open" || item.Status == "Accepted"), cancellationToken))
                throw new PartCorrectionConflictException("Resolve the existing draft or change request before correcting this part.");
            var submissions = await db.ApprovalSequences.AsNoTracking().Where(item => item.PartId == partId).ToListAsync(cancellationToken);
            var current = submissions.SingleOrDefault(item => item.IsCurrent);
            if ((current is null && (submissions.Count != 0 || expectedSubmissionId is not null)) ||
                (current is not null && (current.Id != expectedSubmissionId || expectedRowVersion is null || !current.RowVersion.SequenceEqual(expectedRowVersion))))
                throw new DbUpdateConcurrencyException("The current submission changed. Reload before correcting the part.");
            var documents = await db.Documents.AsNoTracking().Include(item => item.Blob).Where(item => item.PartId == partId).ToListAsync(cancellationToken);
            var pictures = await db.Pictures.AsNoTracking().Include(item => item.Blob).Where(item => item.PartId == partId).ToListAsync(cancellationToken);
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var snapshotId = current?.Id ?? operationId;
            var beforeToken = new StoredPartSnapshot(snapshotId, part, documents, pictures, now).GetContentToken();
            if (!string.Equals(beforeToken, expectedContentToken, StringComparison.Ordinal))
                throw new DbUpdateConcurrencyException("The part or its attachments changed. Reload before correcting the part.");
            if (current is not null)
            {
                var original = await db.PartSubmissionSnapshots.AsNoTracking().Include(item => item.Attachments)
                    .SingleOrDefaultAsync(item => item.Id == current.Id && item.PartId == partId, cancellationToken)
                    ?? throw new InvalidOperationException("The submitted snapshot is missing.");
                var latest = await db.PartMetadataCorrections.AsNoTracking()
                    .Where(item => item.PartId == partId && item.SubmissionId == current.Id)
                    .OrderByDescending(item => item.AuditOrder)
                    .Select(item => item.AfterToken)
                    .FirstOrDefaultAsync(cancellationToken);
                if (!string.Equals(beforeToken, latest ?? original.GetContentToken(), StringComparison.Ordinal))
                    throw new PartCorrectionConflictException("The current content does not match the latest audited state.");
            }
            var before = new ProductPartDetails(part.Name, part.Description, part.Manufacturer, part.Designation, part.ApplicationDate);
            ProductPartService.ApplyMetadata(part, normalized);
            var after = new ProductPartDetails(part.Name, part.Description, part.Manufacturer, part.Designation, part.ApplicationDate);
            var afterToken = new StoredPartSnapshot(snapshotId, part, documents, pictures, now).GetContentToken();
            if (string.Equals(beforeToken, afterToken, StringComparison.Ordinal))
                throw new PartCorrectionConflictException("No part metadata was changed.");
            db.PartMetadataCorrections.Add(new PartMetadataCorrection(operationId, partId, current?.Id, actor, now, reason,
                fingerprint, JsonSerializer.Serialize(before), JsonSerializer.Serialize(after), JsonSerializer.Serialize(productIds), beforeToken, afterToken));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (Guid?)operationId;
        });
    }
}
