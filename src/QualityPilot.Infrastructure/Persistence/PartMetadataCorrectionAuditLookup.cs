using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.ProductParts;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Reads retained administrator metadata corrections for one part.</summary>
public sealed class PartMetadataCorrectionAuditLookup(DbContextOptions<ApplicationDbContext> options)
{
    /// <summary>Returns a bounded page in reverse commit order, including records for deleted parts.</summary>
    /// <param name="partId">The original part identifier.</param>
    /// <param name="before">Exclusive audit-order cursor, or null for the newest page.</param>
    /// <param name="roles">Roles provided by a trusted caller.</param>
    /// <param name="cancellationToken">Cancels the query.</param>
    /// <returns>Audit entries and an optional cursor for the next page.</returns>
    public async Task<PartMetadataCorrectionAuditPage> ListAsync(int partId, long? before, IEnumerable<string> roles, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        if (before is <= 0) throw new ArgumentOutOfRangeException(nameof(before));
        ArgumentNullException.ThrowIfNull(roles);
        if (!roles.Contains("admin", StringComparer.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Only administrators can read part correction audits.");

        await using var db = new ApplicationDbContext(options);
        var query = db.PartMetadataCorrections.AsNoTracking().Where(item => item.PartId == partId);
        if (before.HasValue) query = query.Where(item => item.AuditOrder < before.Value);
        var rows = await query.OrderByDescending(item => item.AuditOrder).Take(51).ToListAsync(cancellationToken);
        var entries = rows.Take(50).Select(item => new PartMetadataCorrectionAuditEntry(
            item.Id, item.SubmissionId, item.UserId, item.IdentityProvider, item.UserDetails,
            DateTime.SpecifyKind(item.OccurredAt, DateTimeKind.Utc), item.Reason,
            ReadDetails(item.BeforeJson), ReadDetails(item.AfterJson), ReadProductIds(item.ProductIdsJson)))
            .ToArray();
        return new PartMetadataCorrectionAuditPage(entries, rows.Count > 50 ? rows[49].AuditOrder : null);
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
            throw new InvalidOperationException("The retained correction details are invalid.");
        return JsonSerializer.Deserialize<ProductPartDetails>(json)
            ?? throw new InvalidOperationException("The retained correction details are invalid.");
    }

    private static int[] ReadProductIds(string json)
    {
        var ids = JsonSerializer.Deserialize<int[]>(json)
            ?? throw new InvalidOperationException("The retained correction product list is invalid.");
        if (ids.Any(id => id <= 0) || ids.Distinct().Count() != ids.Length)
            throw new InvalidOperationException("The retained correction product list is invalid.");
        return ids;
    }
}

/// <summary>A bounded page of correction records.</summary>
/// <param name="Items">The retained correction entries.</param>
/// <param name="NextBefore">Exclusive cursor for the next page, or null.</param>
public sealed record PartMetadataCorrectionAuditPage(IReadOnlyList<PartMetadataCorrectionAuditEntry> Items, long? NextBefore);

/// <summary>An administrator's retained part metadata correction.</summary>
/// <param name="Id">The correction operation identifier.</param>
/// <param name="SubmissionId">The unchanged submission, if any.</param>
/// <param name="UserId">The administrator identifier.</param>
/// <param name="IdentityProvider">The administrator's identity provider.</param>
/// <param name="UserDetails">The administrator's display details.</param>
/// <param name="OccurredAt">The UTC correction time.</param>
/// <param name="Reason">The correction reason.</param>
/// <param name="Before">Metadata before the correction.</param>
/// <param name="After">Metadata after the correction.</param>
/// <param name="ProductIds">The product identifiers affected at correction time.</param>
public sealed record PartMetadataCorrectionAuditEntry(Guid Id, Guid? SubmissionId, string UserId, string IdentityProvider,
    string UserDetails, DateTime OccurredAt, string Reason, ProductPartDetails Before, ProductPartDetails After, IReadOnlyList<int> ProductIds);
