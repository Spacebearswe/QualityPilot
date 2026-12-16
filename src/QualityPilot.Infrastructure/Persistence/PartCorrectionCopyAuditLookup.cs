using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.ProductParts;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Reads retained copy-and-relink correction outcomes for a source part.</summary>
public sealed class PartCorrectionCopyAuditLookup(DbContextOptions<ApplicationDbContext> options)
{
    /// <summary>Returns a bounded page in reverse commit order, including records for deleted parts.</summary>
    /// <param name="sourcePartId">The original source part identifier.</param>
    /// <param name="before">Exclusive audit-order cursor, or null for the newest page.</param>
    /// <param name="roles">Roles provided by a trusted caller.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>Copy audit entries and an optional cursor for the next page.</returns>
    public async Task<PartCorrectionCopyAuditPage> ListAsync(int sourcePartId, long? before,
        IEnumerable<string> roles, CancellationToken cancellationToken)
    {
        if (sourcePartId <= 0) throw new ArgumentOutOfRangeException(nameof(sourcePartId));
        if (before is <= 0) throw new ArgumentOutOfRangeException(nameof(before));
        ArgumentNullException.ThrowIfNull(roles);
        if (!roles.Contains("admin", StringComparer.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Only administrators can read part correction copy audits.");

        await using var db = new ApplicationDbContext(options);
        var query = db.PartCorrectionCopyOperations.AsNoTracking().Where(item => item.SourcePartId == sourcePartId);
        if (before.HasValue) query = query.Where(item => item.AuditOrder < before.Value);
        var rows = await query.OrderByDescending(item => item.AuditOrder).Take(51).ToListAsync(cancellationToken);
        var entries = rows.Take(50).Select(item => new PartCorrectionCopyAuditEntry(
            item.Id, item.SourcePartId, item.ProductId, item.CopyPartId, item.UserId, item.IdentityProvider,
            item.UserDetails, DateTime.SpecifyKind(item.OccurredAt, DateTimeKind.Utc), item.Reason,
            ReadDetails(item.BeforeJson), ReadDetails(item.AfterJson), ReadProductIds(item.SourceProductIdsJson)))
            .ToArray();
        return new PartCorrectionCopyAuditPage(entries, rows.Count > 50 ? rows[49].AuditOrder : null);
    }

    private static ProductPartDetails ReadDetails(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty(nameof(ProductPartDetails.Name), out var name) || name.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty(nameof(ProductPartDetails.Description), out _) ||
            !root.TryGetProperty(nameof(ProductPartDetails.Manufacturer), out _) ||
            !root.TryGetProperty(nameof(ProductPartDetails.Designation), out _) ||
            !root.TryGetProperty(nameof(ProductPartDetails.ApplicationDate), out _))
            throw new InvalidOperationException("The retained correction-copy details are invalid.");
        return JsonSerializer.Deserialize<ProductPartDetails>(json)
            ?? throw new InvalidOperationException("The retained correction-copy details are invalid.");
    }

    private static int[] ReadProductIds(string json)
    {
        var ids = JsonSerializer.Deserialize<int[]>(json)
            ?? throw new InvalidOperationException("The retained correction-copy product list is invalid.");
        if (ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Length)
            throw new InvalidOperationException("The retained correction-copy product list is invalid.");
        return ids;
    }
}

/// <summary>A bounded page of retained correction-copy outcomes.</summary>
/// <param name="Items">The retained copy entries.</param>
/// <param name="NextBefore">Exclusive audit-order cursor for the next page, or null.</param>
public sealed record PartCorrectionCopyAuditPage(IReadOnlyList<PartCorrectionCopyAuditEntry> Items, long? NextBefore);

/// <summary>An administrator's retained shared-part copy operation.</summary>
/// <param name="Id">The idempotent operation identifier.</param>
/// <param name="SourcePartId">The original shared part.</param>
/// <param name="ProductId">The product moved to the copy.</param>
/// <param name="CopyPartId">The new unsubmitted part.</param>
/// <param name="UserId">The administrator identifier.</param>
/// <param name="IdentityProvider">The administrator's identity provider.</param>
/// <param name="UserDetails">The administrator's display details.</param>
/// <param name="OccurredAt">The UTC operation time.</param>
/// <param name="Reason">The administrator's explanation.</param>
/// <param name="Before">Source metadata before the operation.</param>
/// <param name="After">Corrected metadata copied to the selected product.</param>
/// <param name="SourceProductIds">All source product IDs at confirmation time.</param>
public sealed record PartCorrectionCopyAuditEntry(Guid Id, int SourcePartId, int ProductId, int CopyPartId,
    string UserId, string IdentityProvider, string UserDetails, DateTime OccurredAt, string Reason,
    ProductPartDetails Before, ProductPartDetails After, IReadOnlyList<int> SourceProductIds);
