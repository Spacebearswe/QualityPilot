using System.Data;
using Microsoft.EntityFrameworkCore;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Reads a point-in-time token for the persisted part and its attachments.</summary>
public sealed class PartContentTokenLookup(DbContextOptions<ApplicationDbContext> options, TimeProvider timeProvider)
{
    /// <summary>Captures saved content under the workflow part lock.</summary>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="cancellationToken">Cancels the database operation.</param>
    /// <returns>The versioned token, or null if the part does not exist.</returns>
    public async Task<string?> GetAsync(int partId, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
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
            var documents = await db.Documents.AsNoTracking().Include(item => item.Blob)
                .Where(item => item.PartId == partId).ToListAsync(cancellationToken);
            var pictures = await db.Pictures.AsNoTracking().Include(item => item.Blob)
                .Where(item => item.PartId == partId).ToListAsync(cancellationToken);
            var snapshot = new StoredPartSnapshot(Guid.NewGuid(), part, documents, pictures, timeProvider.GetUtcNow().UtcDateTime);
            var token = snapshot.GetContentToken();
            await transaction.CommitAsync(cancellationToken);
            return token;
        });
    }
}
