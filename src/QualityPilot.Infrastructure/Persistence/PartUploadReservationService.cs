using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Persists planned uploads and permanent cancellation tombstones under the part lock.</summary>
/// <remarks>This service is not an upload API; legacy upload routes do not participate in reservations.</remarks>
public sealed class PartUploadReservationService(DbContextOptions<ApplicationDbContext> options,
    UploadReservationCoordination? coordination = null)
{
    /// <summary>Reserves an identifier, or returns the existing matching reservation's cancellation state.</summary>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="id">A caller-generated upload identifier.</param>
    /// <param name="kind">Document or Picture.</param>
    /// <param name="actor">The authenticated owner.</param>
    /// <param name="roles">The authenticated user's roles.</param>
    /// <param name="cancellationToken">Cancels the database operation.</param>
    /// <returns>True when the reservation is cancelled; otherwise false.</returns>
    public Task<bool> ReserveAsync(int partId, Guid id, string kind, ApprovalActor actor, IEnumerable<string> roles, CancellationToken cancellationToken) =>
        ChangeAsync(partId, id, kind, actor, roles, false, cancellationToken);

    /// <summary>Cancels a reservation, including one whose reserve request has not yet arrived.</summary>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="id">The caller-generated upload identifier.</param>
    /// <param name="kind">Document or Picture.</param>
    /// <param name="actor">The authenticated owner.</param>
    /// <param name="roles">The authenticated user's roles.</param>
    /// <param name="cancellationToken">Cancels the database operation.</param>
    /// <returns>True when the reservation is cancelled.</returns>
    public Task<bool> CancelAsync(int partId, Guid id, string kind, ApprovalActor actor, IEnumerable<string> roles, CancellationToken cancellationToken) =>
        ChangeAsync(partId, id, kind, actor, roles, true, cancellationToken);

    private async Task<bool> ChangeAsync(int partId, Guid id, string kind, ApprovalActor actor, IEnumerable<string> roles,
        bool cancel, CancellationToken cancellationToken)
    {
        ValidateRequest(partId, id, kind, actor, roles);

        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var reservation = await db.PartUploadReservations.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
            if (reservation is not null)
            {
                ValidateOwner(reservation, partId, kind, actor);
                if (reservation.AttachmentId is not null)
                    throw new UploadReservationConflictException("The upload is already completed.");
                if (cancel) reservation.Cancel();
            }
            else
            {
                if (!cancel && await db.ApprovalSequences.AnyAsync(item => item.PartId == partId, cancellationToken))
                    throw new UploadReservationConflictException("Uploads cannot be reserved for a submitted part.");
                if (!cancel && coordination?.IsEnabled == true &&
                    await db.PartUploadReservations.AnyAsync(item => item.PartId == partId && !item.IsCancelled && item.AttachmentId == null, cancellationToken))
                    throw new UploadReservationConflictException("Another reserved attachment upload is still unresolved.");
                reservation = new StoredPartUploadReservation(id, partId, kind, actor, cancel);
                db.PartUploadReservations.Add(reservation);
            }
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return reservation.IsCancelled;
        });
    }

    internal static void ValidateRequest(int partId, Guid id, string kind, ApprovalActor actor, IEnumerable<string> roles)
    {
        ValidateIdentity(partId, id, actor, roles);
        if (kind is not ("Document" or "Picture")) throw new ArgumentException("An upload must be a Document or Picture.", nameof(kind));
    }

    internal static void ValidateIdentity(int partId, Guid id, ApprovalActor actor, IEnumerable<string> roles)
    {
        if (id == Guid.Empty) throw new ArgumentException("An upload identifier is required.", nameof(id));
        ValidateOwnerAccess(partId, actor, roles);
    }

    internal static void ValidateOwnerAccess(int partId, ApprovalActor actor, IEnumerable<string> roles)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(roles);
        if (string.IsNullOrWhiteSpace(actor.UserId) || actor.UserId.Length > 200 ||
            string.IsNullOrWhiteSpace(actor.IdentityProvider) || actor.IdentityProvider.Length > 100)
            throw new ArgumentException("A valid authenticated user identity is required.", nameof(actor));
        if (!roles.Any(role => string.Equals(role, "editor", StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)))
            throw new UnauthorizedAccessException("Only editors and administrators can manage uploads.");
    }

    internal static void ValidateOwner(StoredPartUploadReservation reservation, int partId, string kind, ApprovalActor actor)
    {
        if (reservation.PartId != partId || !string.Equals(reservation.Kind, kind, StringComparison.Ordinal) ||
            !string.Equals(reservation.UserId, actor.UserId, StringComparison.Ordinal) ||
            !string.Equals(reservation.IdentityProvider, actor.IdentityProvider, StringComparison.Ordinal))
            throw new UploadReservationConflictException("The upload identifier belongs to a different reservation.");
    }
}
