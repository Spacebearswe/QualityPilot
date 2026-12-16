using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.ProductParts;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Reads a consistent point-in-time baseline for a potential part correction.</summary>
public sealed class PartCorrectionPreparationLookup(DbContextOptions<ApplicationDbContext> options, TimeProvider timeProvider)
{
    /// <summary>Captures part content, linked products and submission version under the workflow lock.</summary>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="roles">Roles from a trusted caller.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>The baseline, or null when the part does not exist.</returns>
    public async Task<PartCorrectionPreparation?> GetAsync(int partId, IEnumerable<string> roles, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        ArgumentNullException.ThrowIfNull(roles);
        if (!roles.Contains("admin", StringComparer.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Only administrators can prepare part corrections.");

        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var part = await PartTransactionLock.TryAcquireAsync(db, partId, cancellationToken);
            if (part is null)
            {
                await transaction.CommitAsync(cancellationToken);
                return null;
            }
            db.ProductParts.Attach(part);
            await db.Entry(part).Collection(item => item.Products).LoadAsync(cancellationToken);
            var products = part.Products.OrderBy(item => item.Id)
                .Select(item => new PartCorrectionProduct(item.Id, item.Name)).ToArray();
            var submissions = await db.ApprovalSequences.AsNoTracking().Where(item => item.PartId == partId).ToListAsync(cancellationToken);
            var current = submissions.SingleOrDefault(item => item.IsCurrent);
            if (current is null && submissions.Count != 0)
                throw new InvalidOperationException("The part has submission history but no current submission.");
            var documents = await db.Documents.AsNoTracking().Include(item => item.Blob)
                .Where(item => item.PartId == partId).ToListAsync(cancellationToken);
            var pictures = await db.Pictures.AsNoTracking().Include(item => item.Blob)
                .Where(item => item.PartId == partId).ToListAsync(cancellationToken);
            var token = new StoredPartSnapshot(current?.Id ?? Guid.NewGuid(), part, documents, pictures,
                timeProvider.GetUtcNow().UtcDateTime).GetContentToken();
            var result = new PartCorrectionPreparation(part.Id,
                new ProductPartDetails(part.Name, part.Description, part.Manufacturer, part.Designation, part.ApplicationDate),
                products, token, current?.Id, current?.RowVersion);
            await transaction.CommitAsync(cancellationToken);
            return result;
        });
    }
}

/// <summary>A point-in-time baseline, not a reservation or authorization to correct.</summary>
/// <param name="PartId">The part identifier.</param>
/// <param name="Details">Current persisted metadata.</param>
/// <param name="Products">Linked products affected by a shared-part correction.</param>
/// <param name="ContentToken">Versioned digest of metadata and attachment contents.</param>
/// <param name="SubmissionId">Current submission identifier, if submitted.</param>
/// <param name="RowVersion">Current submission version, if submitted.</param>
public sealed record PartCorrectionPreparation(int PartId, ProductPartDetails Details, IReadOnlyList<PartCorrectionProduct> Products,
    string ContentToken, Guid? SubmissionId, byte[]? RowVersion);

/// <summary>A product currently linked to a part.</summary>
/// <param name="Id">Product identifier.</param>
/// <param name="Name">Product name at the time of the read.</param>
public sealed record PartCorrectionProduct(int Id, string Name);
