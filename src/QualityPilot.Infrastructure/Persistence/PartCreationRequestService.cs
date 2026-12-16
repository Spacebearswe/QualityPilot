using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>A retained creation outcome; a null snapshot represents cancellation.</summary>
/// <param name="Part">The original part snapshot, or null if cancelled.</param>
public sealed record PartCreationOutcome(ProductPartDto? Part);

/// <summary>Indicates that a creation identifier is already bound to another request.</summary>
public sealed class PartCreationConflictException(string message) : InvalidOperationException(message);

/// <summary>Atomically creates parts or retains cancellation tombstones for caller-generated identifiers.</summary>
public sealed class PartCreationRequestService(DbContextOptions<ApplicationDbContext> options)
{
    /// <summary>Creates a part once or returns the matching retained outcome.</summary>
    /// <param name="productId">The product to link to.</param>
    /// <param name="requestId">The caller-generated request identifier.</param>
    /// <param name="details">The original part details.</param>
    /// <param name="actor">The authenticated request owner.</param>
    /// <param name="roles">The owner's current roles.</param>
    /// <param name="cancellationToken">Cancels database operations.</param>
    /// <returns>The committed snapshot or a cancellation outcome.</returns>
    public Task<PartCreationOutcome> CreateAsync(int productId, Guid requestId, ProductPartDetails details,
        ApprovalActor actor, IEnumerable<string> roles, CancellationToken cancellationToken) =>
        ChangeAsync(productId, requestId, details, actor, roles, false, cancellationToken);

    /// <summary>Retains a cancellation tombstone or returns the existing completed outcome.</summary>
    /// <param name="productId">The intended product.</param>
    /// <param name="requestId">The caller-generated request identifier.</param>
    /// <param name="details">The original part details.</param>
    /// <param name="actor">The authenticated request owner.</param>
    /// <param name="roles">The owner's current roles.</param>
    /// <param name="cancellationToken">Cancels database operations.</param>
    /// <returns>The cancellation outcome or the previously committed snapshot.</returns>
    public Task<PartCreationOutcome> CancelAsync(int productId, Guid requestId, ProductPartDetails details,
        ApprovalActor actor, IEnumerable<string> roles, CancellationToken cancellationToken) =>
        ChangeAsync(productId, requestId, details, actor, roles, true, cancellationToken);

    /// <summary>Looks up an owner's retained result without proving that an absent request cannot arrive later.</summary>
    /// <param name="productId">The intended product.</param>
    /// <param name="requestId">The caller-generated request identifier.</param>
    /// <param name="actor">The authenticated request owner.</param>
    /// <param name="roles">The owner's current roles.</param>
    /// <param name="cancellationToken">Cancels database operations.</param>
    /// <returns>The retained outcome, or null if absent or owned by another user.</returns>
    public async Task<PartCreationOutcome?> GetAsync(int productId, Guid requestId, ApprovalActor actor,
        IEnumerable<string> roles, CancellationToken cancellationToken)
    {
        ValidateIdentity(productId, requestId, actor, roles);
        await using var db = new ApplicationDbContext(options);
        var stored = await db.PartCreationRequests.AsNoTracking().SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken);
        return stored is null || !MatchesOwner(stored, productId, actor) ? null : ToOutcome(stored);
    }

    private async Task<PartCreationOutcome> ChangeAsync(int productId, Guid requestId, ProductPartDetails details,
        ApprovalActor actor, IEnumerable<string> roles, bool cancel, CancellationToken cancellationToken)
    {
        ValidateIdentity(productId, requestId, actor, roles);
        ProductPartService.Validate(details);
        var normalized = details with
        {
            Description = details.Description?.Trim() ?? string.Empty,
            Manufacturer = details.Manufacturer?.Trim() ?? string.Empty,
            Designation = details.Designation?.Trim() ?? string.Empty
        };
        var fingerprint = "v1:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(normalized))));
        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            if (!db.Database.IsSqlServer())
                throw new InvalidOperationException("Part creation coordination requires SQL Server.");
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            // UPDLOCK and HOLDLOCK protect the unique key range even when the request is absent.
            var rows = await db.PartCreationRequests.FromSqlInterpolated($"SELECT * FROM [PartCreationRequests] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {requestId}")
                .ToListAsync(cancellationToken);
            var stored = rows.SingleOrDefault();
            if (stored is not null)
            {
                if (!MatchesOwner(stored, productId, actor) || !string.Equals(stored.Fingerprint, fingerprint, StringComparison.Ordinal))
                    throw new PartCreationConflictException("The creation identifier belongs to a different request.");
                var existing = ToOutcome(stored);
                await transaction.CommitAsync(cancellationToken);
                return existing;
            }

            ProductPartDto? snapshot = null;
            if (!cancel)
            {
                var product = await db.Products.SingleOrDefaultAsync(item => item.Id == productId, cancellationToken)
                    ?? throw new KeyNotFoundException("The product does not exist.");
                var part = new ProductPart(normalized.Name, normalized.Description!, normalized.Manufacturer!, normalized.Designation!, normalized.ApplicationDate);
                part.Products.Add(product);
                db.ProductParts.Add(part);
                await db.SaveChangesAsync(cancellationToken);
                snapshot = new ProductPartDto(part.Id, part.Name, part.Description, part.Manufacturer, part.Designation, part.ApplicationDate);
            }
            db.PartCreationRequests.Add(new StoredPartCreationRequest(requestId, productId, actor, fingerprint,
                snapshot is null ? null : JsonSerializer.Serialize(snapshot)));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new PartCreationOutcome(snapshot);
        });
    }

    private static void ValidateIdentity(int productId, Guid requestId, ApprovalActor actor, IEnumerable<string> roles)
    {
        if (productId <= 0) throw new ArgumentOutOfRangeException(nameof(productId));
        if (requestId == Guid.Empty) throw new ArgumentException("A creation identifier is required.", nameof(requestId));
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(roles);
        if (string.IsNullOrWhiteSpace(actor.UserId) || actor.UserId.Length > 200 ||
            string.IsNullOrWhiteSpace(actor.IdentityProvider) || actor.IdentityProvider.Length > 100)
            throw new ArgumentException("A valid authenticated user identity is required.", nameof(actor));
        if (!roles.Any(role => string.Equals(role, "editor", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)))
            throw new UnauthorizedAccessException("Only editors and administrators can manage creation requests.");
    }

    private static bool MatchesOwner(StoredPartCreationRequest stored, int productId, ApprovalActor actor) =>
        stored.ProductId == productId && string.Equals(stored.UserId, actor.UserId, StringComparison.Ordinal) &&
        string.Equals(stored.IdentityProvider, actor.IdentityProvider, StringComparison.Ordinal);

    private static PartCreationOutcome ToOutcome(StoredPartCreationRequest stored) => new(stored.SnapshotJson is null
        ? null
        : JsonSerializer.Deserialize<ProductPartDto>(stored.SnapshotJson) ?? throw new InvalidOperationException("The retained creation snapshot is invalid."));
}
