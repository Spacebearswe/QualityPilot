using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Api.Services;

/// <summary>Reads product, linked parts and current approvals for a bill of materials.</summary>
public sealed class BillOfMaterialsReportService(DbContextOptions<ApplicationDbContext> options, TimeProvider timeProvider)
{
    /// <summary>Reads a consistent report without modifying the product or its parts.</summary>
    /// <param name="productId">The product identifier.</param>
    /// <param name="cancellationToken">Cancels the database read.</param>
    /// <returns>The report data, or null when the product does not exist.</returns>
    public async Task<BillOfMaterialsReport?> GetAsync(int productId, CancellationToken cancellationToken)
    {
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var product = await db.Products.AsNoTracking().Where(item => item.Id == productId)
                .Select(item => new { item.Id, item.Name }).SingleOrDefaultAsync(cancellationToken);
            if (product is null) return null;
            var rows = await (from part in db.ProductParts.AsNoTracking()
                              where part.Products.Any(item => item.Id == productId)
                              join sequence in db.ApprovalSequences.AsNoTracking().Where(item => item.IsCurrent)
                                  on part.Id equals sequence.PartId into sequences
                              from sequence in sequences.DefaultIfEmpty()
                              orderby part.Name, part.Id
                              select new { part.Id, part.Name, part.Manufacturer, part.Designation, Sequence = sequence })
                .ToListAsync(cancellationToken);
            var capturedAt = timeProvider.GetUtcNow();
            var items = rows.Select(row =>
            {
                var sequence = row.Sequence?.Restore();
                return new BillOfMaterialsReportPart(row.Id, row.Name, row.Manufacturer,
                    row.Designation, Status(sequence, "applied"), Status(sequence, "technical"),
                    Status(sequence, "environmental"));
            }).ToArray();
            await transaction.CommitAsync(cancellationToken);
            return new BillOfMaterialsReport(product.Id, product.Name, capturedAt, items);
        });
    }

    private static string Status(ApprovalSequence? sequence, string key) => sequence is null
        ? "Not submitted"
        : sequence.Steps.FirstOrDefault(step => string.Equals(step.Definition.Key, key, StringComparison.OrdinalIgnoreCase)).Status ?? "Unavailable";
}

/// <summary>Point-in-time report data for a product.</summary>
public sealed record BillOfMaterialsReport(int ProductId, string ProductName, DateTimeOffset CapturedAt, IReadOnlyList<BillOfMaterialsReportPart> Parts);

/// <summary>A part and its current approval statuses.</summary>
public sealed record BillOfMaterialsReportPart(int Id, string Name, string Manufacturer, string Designation, string Applied, string Technical, string Environment);
