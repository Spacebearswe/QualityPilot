using Microsoft.EntityFrameworkCore;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Acquires the SQL Server part-row lock used to coordinate workflow operations.</summary>
/// <remarks>Every participating operation must acquire this lock before reading or writing part-related state and hold its transaction until completion.</remarks>
internal static class PartTransactionLock
{
    internal static async Task<ProductPart> AcquireAsync(ApplicationDbContext db, int partId, CancellationToken cancellationToken) =>
        await TryAcquireAsync(db, partId, cancellationToken) ?? throw new KeyNotFoundException("The part does not exist.");

    internal static async Task<ProductPart?> TryAcquireAsync(ApplicationDbContext db, int partId, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A transaction is required to lock a part.");
        }
        if (!db.Database.IsSqlServer())
        {
            throw new InvalidOperationException("The part workflow lock requires SQL Server.");
        }

        var parts = await db.ProductParts
            .FromSqlInterpolated($"SELECT * FROM [ProductParts] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {partId}")
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return parts.SingleOrDefault();
    }
}
