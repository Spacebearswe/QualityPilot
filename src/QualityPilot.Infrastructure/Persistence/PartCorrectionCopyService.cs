using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Creates an audited corrected part copy and moves one product link atomically.</summary>
public sealed class PartCorrectionCopyService(DbContextOptions<ApplicationDbContext> options, TimeProvider timeProvider)
{
    /// <summary>Creates or identically replays a corrected copy for one linked product.</summary>
    /// <param name="operationId">Stable caller-generated idempotency identifier.</param>
    /// <param name="sourcePartId">The existing shared part.</param>
    /// <param name="productId">The one product to move to the copy.</param>
    /// <param name="details">Corrected metadata for the copy.</param>
    /// <param name="expectedContentToken">Content token captured before editing.</param>
    /// <param name="expectedSubmissionId">Current submission identifier, or null when unsubmitted.</param>
    /// <param name="expectedRowVersion">Current submission rowversion, or null when unsubmitted.</param>
    /// <param name="expectedProductIds">Exact product IDs confirmed by the administrator.</param>
    /// <param name="actor">Authenticated administrator identity.</param>
    /// <param name="roles">Authenticated administrator roles.</param>
    /// <param name="reason">Required correction explanation.</param>
    /// <param name="cancellationToken">Cancels database operations.</param>
    /// <returns>The new part ID, or null when a matching cancellation fence won.</returns>
    public async Task<int?> CopyForProductAsync(Guid operationId, int sourcePartId, int productId,
        ProductPartDetails details, string expectedContentToken, Guid? expectedSubmissionId, byte[]? expectedRowVersion,
        IReadOnlyCollection<int> expectedProductIds, ApprovalActor actor, IEnumerable<string> roles,
        string reason, CancellationToken cancellationToken)
    {
        Validate(operationId, sourcePartId, productId, details, expectedContentToken, expectedSubmissionId,
            expectedRowVersion, expectedProductIds, actor, roles, reason);
        var normalized = Normalize(details);
        var productIds = expectedProductIds.Order().ToArray();
        var fingerprint = CreateFingerprint(sourcePartId, productId, normalized, expectedContentToken,
            expectedSubmissionId, expectedRowVersion, productIds, actor, reason);
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync<int?>(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            if (!db.Database.IsSqlServer())
                throw new InvalidOperationException("Part correction copies require SQL Server.");
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var correction = (await db.PartMetadataCorrections
                .FromSqlInterpolated($"SELECT * FROM [PartMetadataCorrections] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {operationId}")
                .ToListAsync(cancellationToken)).SingleOrDefault();
            var cancellation = (await db.PartCorrectionCancellations
                .FromSqlInterpolated($"SELECT * FROM [PartCorrectionCancellations] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {operationId}")
                .ToListAsync(cancellationToken)).SingleOrDefault();
            var existing = (await db.PartCorrectionCopyOperations
                .FromSqlInterpolated($"SELECT * FROM [PartCorrectionCopyOperations] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {operationId}")
                .ToListAsync(cancellationToken)).SingleOrDefault();
            if (correction is not null)
                throw new PartCorrectionConflictException("The operation identifier is already used by another correction operation.");
            if (cancellation is not null)
            {
                EnsureMatchingCancellation(cancellation, sourcePartId, fingerprint);
                await transaction.CommitAsync(cancellationToken);
                return null;
            }
            if (existing is not null)
            {
                if (!string.Equals(existing.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                    throw new PartCorrectionConflictException("The copy operation identifier belongs to another request.");
                await transaction.CommitAsync(cancellationToken);
                return existing.CopyPartId;
            }

            var source = await PartTransactionLock.AcquireAsync(db, sourcePartId, cancellationToken);
            db.ProductParts.Attach(source);
            await db.Entry(source).Collection(item => item.Products).LoadAsync(cancellationToken);
            var linkedProductIds = source.Products.Select(item => item.Id).Order().ToArray();
            if (!linkedProductIds.SequenceEqual(productIds) || !linkedProductIds.Contains(productId))
                throw new DbUpdateConcurrencyException("Linked products changed or the selected product is no longer linked. Reload and confirm the scope.");
            if (await db.PartUploadReservations.AnyAsync(item => item.PartId == sourcePartId && !item.IsCancelled && item.AttachmentId == null, cancellationToken))
                throw new PartCorrectionConflictException("Resolve pending uploads before copying this part.");
            if (await db.PartDrafts.AnyAsync(item => item.PartId == sourcePartId, cancellationToken) ||
                await db.PartChangeRequests.AnyAsync(item => item.PartId == sourcePartId && (item.Status == "Open" || item.Status == "Accepted"), cancellationToken))
                throw new PartCorrectionConflictException("Resolve the existing draft or change request before copying this part.");

            var submissions = await db.ApprovalSequences.AsNoTracking().Where(item => item.PartId == sourcePartId).ToListAsync(cancellationToken);
            var current = submissions.SingleOrDefault(item => item.IsCurrent);
            if ((current is null && (submissions.Count != 0 || expectedSubmissionId is not null)) ||
                (current is not null && (current.Id != expectedSubmissionId || expectedRowVersion is null || !current.RowVersion.SequenceEqual(expectedRowVersion))))
                throw new DbUpdateConcurrencyException("The current submission changed. Reload before copying the part.");

            var documents = await db.Documents.AsNoTracking().Include(item => item.Blob)
                .Where(item => item.PartId == sourcePartId).ToListAsync(cancellationToken);
            var pictures = await db.Pictures.AsNoTracking().Include(item => item.Blob)
                .Where(item => item.PartId == sourcePartId).ToListAsync(cancellationToken);
            var now = timeProvider.GetUtcNow().UtcDateTime;
            var beforeToken = new StoredPartSnapshot(current?.Id ?? operationId, source, documents, pictures, now).GetContentToken();
            if (!string.Equals(beforeToken, expectedContentToken, StringComparison.Ordinal))
                throw new DbUpdateConcurrencyException("The part or its attachments changed. Reload before copying the part.");
            if (current is not null)
            {
                var original = await db.PartSubmissionSnapshots.AsNoTracking().Include(item => item.Attachments)
                    .SingleOrDefaultAsync(item => item.Id == current.Id && item.PartId == sourcePartId, cancellationToken)
                    ?? throw new InvalidOperationException("The submitted snapshot is missing.");
                var latest = await db.PartMetadataCorrections.AsNoTracking()
                    .Where(item => item.PartId == sourcePartId && item.SubmissionId == current.Id)
                    .OrderByDescending(item => item.AuditOrder)
                    .Select(item => item.AfterToken)
                    .FirstOrDefaultAsync(cancellationToken);
                if (!string.Equals(beforeToken, latest ?? original.GetContentToken(), StringComparison.Ordinal))
                    throw new PartCorrectionConflictException("The current content does not match the latest audited state.");
            }
            if (documents.Any(item => item.Blob is null) || pictures.Any(item => item.Blob is null))
                throw new PartCorrectionConflictException("A source attachment has no content and cannot be copied.");

            var before = new ProductPartDetails(source.Name, source.Description, source.Manufacturer, source.Designation, source.ApplicationDate);
            var copy = new ProductPart(normalized.Name, normalized.Description ?? string.Empty, normalized.Manufacturer ?? string.Empty,
                normalized.Designation ?? string.Empty, normalized.ApplicationDate);
            var selectedProduct = source.Products.Single(item => item.Id == productId);
            source.Products.Remove(selectedProduct);
            copy.Products.Add(selectedProduct);
            db.ProductParts.Add(copy);
            await db.SaveChangesAsync(cancellationToken);

            var createdDocuments = new List<Document>();
            foreach (var sourceDocument in documents.Where(item => item.ReplacedByDocumentId == 0))
            {
                var blob = sourceDocument.Blob!;
                var document = new Document(sourceDocument.Name, now, sourceDocument.Notes, copy.Id, productId: productId);
                document.SetBlob(new DocumentBlob(blob.OriginalBytes.ToArray(), blob.ThumbnailBytes.ToArray(), blob.ContentType));
                createdDocuments.Add(document);
                db.Documents.Add(document);
            }
            var createdPictures = new List<Picture>();
            foreach (var sourcePicture in pictures.Where(item => item.ReplacedByPictureId == 0))
            {
                var blob = sourcePicture.Blob!;
                var picture = new Picture(sourcePicture.Name, now, sourcePicture.Notes, copy.Id, productId: productId);
                picture.SetBlob(new PictureBlob(blob.OriginalBytes.ToArray(), blob.ThumbnailBytes.ToArray(), blob.ContentType));
                createdPictures.Add(picture);
                db.Pictures.Add(picture);
            }
            await db.SaveChangesAsync(cancellationToken);
            var copyToken = new StoredPartSnapshot(operationId, copy, createdDocuments, createdPictures, now).GetContentToken();
            var after = new ProductPartDetails(copy.Name, copy.Description, copy.Manufacturer, copy.Designation, copy.ApplicationDate);
            db.PartCorrectionCopyOperations.Add(new PartCorrectionCopyOperation(operationId, sourcePartId, productId, copy.Id,
                actor, now, reason, fingerprint, JsonSerializer.Serialize(before), JsonSerializer.Serialize(after),
                JsonSerializer.Serialize(productIds), beforeToken, copyToken));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return copy.Id;
        });
    }

    /// <summary>Fences a matching copy request or reports its committed copy identifier.</summary>
    /// <param name="operationId">The original caller-generated operation identifier.</param>
    /// <param name="sourcePartId">The original shared part.</param>
    /// <param name="productId">The product selected for the copy.</param>
    /// <param name="details">The original corrected metadata.</param>
    /// <param name="expectedContentToken">The original content token.</param>
    /// <param name="expectedSubmissionId">The original submission identifier, or null.</param>
    /// <param name="expectedRowVersion">The original submission rowversion, or null.</param>
    /// <param name="expectedProductIds">The original confirmed product IDs.</param>
    /// <param name="actor">The original authenticated administrator.</param>
    /// <param name="roles">The administrator's current roles.</param>
    /// <param name="reason">The original correction explanation.</param>
    /// <param name="cancellationToken">Cancels database operations.</param>
    /// <returns>The committed copy ID, or null when the operation is durably fenced.</returns>
    public async Task<int?> CancelForProductAsync(Guid operationId, int sourcePartId, int productId,
        ProductPartDetails details, string expectedContentToken, Guid? expectedSubmissionId, byte[]? expectedRowVersion,
        IReadOnlyCollection<int> expectedProductIds, ApprovalActor actor, IEnumerable<string> roles,
        string reason, CancellationToken cancellationToken)
    {
        Validate(operationId, sourcePartId, productId, details, expectedContentToken, expectedSubmissionId,
            expectedRowVersion, expectedProductIds, actor, roles, reason);
        var normalized = Normalize(details);
        var productIds = expectedProductIds.Order().ToArray();
        var fingerprint = CreateFingerprint(sourcePartId, productId, normalized, expectedContentToken,
            expectedSubmissionId, expectedRowVersion, productIds, actor, reason);
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync<int?>(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            if (!db.Database.IsSqlServer())
                throw new InvalidOperationException("Part correction copies require SQL Server.");
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var correction = (await db.PartMetadataCorrections
                .FromSqlInterpolated($"SELECT * FROM [PartMetadataCorrections] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {operationId}")
                .ToListAsync(cancellationToken)).SingleOrDefault();
            var cancellation = (await db.PartCorrectionCancellations
                .FromSqlInterpolated($"SELECT * FROM [PartCorrectionCancellations] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {operationId}")
                .ToListAsync(cancellationToken)).SingleOrDefault();
            var existing = (await db.PartCorrectionCopyOperations
                .FromSqlInterpolated($"SELECT * FROM [PartCorrectionCopyOperations] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {operationId}")
                .ToListAsync(cancellationToken)).SingleOrDefault();
            if (correction is not null)
                throw new PartCorrectionConflictException("The operation identifier is already used by another correction operation.");
            if (cancellation is not null)
            {
                EnsureMatchingCancellation(cancellation, sourcePartId, fingerprint);
                await transaction.CommitAsync(cancellationToken);
                return null;
            }
            if (existing is not null)
            {
                if (!string.Equals(existing.RequestFingerprint, fingerprint, StringComparison.Ordinal))
                    throw new PartCorrectionConflictException("The copy operation identifier belongs to another request.");
                await transaction.CommitAsync(cancellationToken);
                return existing.CopyPartId;
            }
            db.PartCorrectionCancellations.Add(new PartCorrectionCancellation(
                operationId, sourcePartId, fingerprint, timeProvider.GetUtcNow().UtcDateTime));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        });
    }

    private static ProductPartDetails Normalize(ProductPartDetails details) => details with
    {
        Description = details.Description?.Trim() ?? string.Empty,
        Manufacturer = details.Manufacturer?.Trim() ?? string.Empty,
        Designation = details.Designation?.Trim() ?? string.Empty
    };

    private static string CreateFingerprint(int sourcePartId, int productId, ProductPartDetails normalized,
        string expectedContentToken, Guid? expectedSubmissionId, byte[]? expectedRowVersion,
        int[] productIds, ApprovalActor actor, string reason)
    {
        var request = JsonSerializer.Serialize(new
        {
            sourcePartId, productId, normalized, expectedContentToken, expectedSubmissionId,
            expectedRowVersion, productIds, actor.UserId, actor.IdentityProvider, actor.UserDetails, reason
        });
        return "v1:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(request)));
    }

    private static void EnsureMatchingCancellation(PartCorrectionCancellation cancellation, int sourcePartId, string fingerprint)
    {
        if (cancellation.PartId != sourcePartId ||
            !string.Equals(cancellation.RequestFingerprint, fingerprint, StringComparison.Ordinal))
            throw new PartCorrectionConflictException("The copy operation identifier belongs to another request.");
    }

    private static void Validate(Guid operationId, int sourcePartId, int productId, ProductPartDetails details,
        string expectedContentToken, Guid? expectedSubmissionId, byte[]? expectedRowVersion,
        IReadOnlyCollection<int> expectedProductIds, ApprovalActor actor, IEnumerable<string> roles, string reason)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An operation identifier is required.", nameof(operationId));
        if (sourcePartId <= 0) throw new ArgumentOutOfRangeException(nameof(sourcePartId));
        if (productId <= 0) throw new ArgumentOutOfRangeException(nameof(productId));
        ProductPartService.Validate(details);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(expectedProductIds);
        if (!roles.Contains("admin", StringComparer.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Only administrators can create correction copies.");
        if (string.IsNullOrWhiteSpace(actor.UserId) || actor.UserId.Length > 200 ||
            string.IsNullOrWhiteSpace(actor.IdentityProvider) || actor.IdentityProvider.Length > 100 ||
            string.IsNullOrWhiteSpace(actor.UserDetails) || actor.UserDetails.Length > 200)
            throw new ArgumentException("A valid authenticated administrator is required.", nameof(actor));
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 2000)
            throw new ArgumentException("A correction reason of at most 2000 characters is required.", nameof(reason));
        if (string.IsNullOrWhiteSpace(expectedContentToken) || !System.Text.RegularExpressions.Regex.IsMatch(expectedContentToken, "^v1:[A-F0-9]{64}$"))
            throw new ArgumentException("A valid content token is required.", nameof(expectedContentToken));
        if (expectedSubmissionId == Guid.Empty || (expectedSubmissionId is null) != (expectedRowVersion is null) ||
            (expectedRowVersion is not null && expectedRowVersion.Length != 8))
            throw new ArgumentException("The submission identifier and rowversion must be supplied together.");
        var productIds = expectedProductIds.ToArray();
        if (productIds.Any(id => id <= 0) || productIds.Distinct().Count() != productIds.Length || !productIds.Contains(productId))
            throw new ArgumentException("Product identifiers must be positive, unique, and include the selected product.", nameof(expectedProductIds));
    }
}
