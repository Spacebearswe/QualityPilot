using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>A point-in-time view of an upload reservation.</summary>
/// <param name="PartId">The intended part.</param>
/// <param name="ReservationId">The caller-generated upload identifier.</param>
/// <param name="Kind">The intended attachment kind.</param>
/// <param name="Status">Pending, Completed or Cancelled.</param>
/// <param name="AttachmentId">The attachment created by a completed upload, if any.</param>
public sealed record PartUploadReservationView(int PartId, Guid ReservationId, string Kind, string Status, int? AttachmentId);

/// <summary>A bounded page of the owner's reservations for a part.</summary>
/// <param name="Items">The reservations in this page.</param>
/// <param name="NextOffset">The next offset, or null when no more rows were observed.</param>
public sealed record PartUploadReservationPage(IReadOnlyList<PartUploadReservationView> Items, int? NextOffset);

/// <summary>Reads an upload reservation without changing its state.</summary>
public sealed class PartUploadReservationLookup(DbContextOptions<ApplicationDbContext> options)
{
    /// <summary>Returns a reservation owned by the authenticated editor or administrator.</summary>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="reservationId">The caller-generated upload identifier.</param>
    /// <param name="actor">The authenticated user.</param>
    /// <param name="roles">The authenticated user's roles.</param>
    /// <param name="cancellationToken">Cancels the database operation.</param>
    /// <returns>The current view, or null if the reservation does not belong to this user and part or does not exist.</returns>
    /// <remarks>A missing or pending reservation does not prove that an earlier request cannot still commit.</remarks>
    public async Task<PartUploadReservationView?> GetAsync(int partId, Guid reservationId, ApprovalActor actor,
        IEnumerable<string> roles, CancellationToken cancellationToken)
    {
        PartUploadReservationService.ValidateIdentity(partId, reservationId, actor, roles);
        await using var db = new ApplicationDbContext(options);
        var reservation = await db.PartUploadReservations.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == reservationId, cancellationToken);
        if (reservation is null || reservation.PartId != partId ||
            !string.Equals(reservation.UserId, actor.UserId, StringComparison.Ordinal) ||
            !string.Equals(reservation.IdentityProvider, actor.IdentityProvider, StringComparison.Ordinal))
            return null;

        return ToView(reservation);
    }

    /// <summary>Lists one page of reservations owned by the authenticated editor or administrator.</summary>
    /// <param name="partId">The saved part identifier.</param>
    /// <param name="offset">The zero-based position, at most 1,000,000.</param>
    /// <param name="actor">The authenticated user.</param>
    /// <param name="roles">The authenticated user's roles.</param>
    /// <param name="cancellationToken">Cancels the database operation.</param>
    /// <returns>A page of up to 50 reservations. Missing parts return an empty page.</returns>
    /// <remarks>Each page is a separate point-in-time read; concurrent inserts or deletions can shift offsets.</remarks>
    public async Task<PartUploadReservationPage> ListAsync(int partId, int offset, ApprovalActor actor,
        IEnumerable<string> roles, CancellationToken cancellationToken)
    {
        PartUploadReservationService.ValidateOwnerAccess(partId, actor, roles);
        if (offset is < 0 or > 1000000) throw new ArgumentOutOfRangeException(nameof(offset));
        await using var db = new ApplicationDbContext(options);
        var rows = await db.PartUploadReservations.AsNoTracking()
            .Where(item => item.PartId == partId &&
                EF.Functions.Collate(item.UserId, "Latin1_General_100_BIN2") == actor.UserId &&
                EF.Functions.DataLength(item.UserId) == actor.UserId.Length * 2 &&
                EF.Functions.Collate(item.IdentityProvider, "Latin1_General_100_BIN2") == actor.IdentityProvider &&
                EF.Functions.DataLength(item.IdentityProvider) == actor.IdentityProvider.Length * 2)
            .OrderBy(item => item.Id).Skip(offset).Take(51).ToListAsync(cancellationToken);
        if (rows.Any(item => !string.Equals(item.UserId, actor.UserId, StringComparison.Ordinal) ||
                             !string.Equals(item.IdentityProvider, actor.IdentityProvider, StringComparison.Ordinal)))
            throw new InvalidOperationException("The upload reservation owner comparison was inconsistent.");
        if (rows.Count > 50 && offset > 999950)
            throw new InvalidOperationException("The upload reservation listing exceeds its maximum offset.");
        var next = rows.Count > 50 ? offset + 50 : (int?)null;
        return new PartUploadReservationPage(rows.Take(50).Select(ToView).ToArray(), next);
    }

    private static PartUploadReservationView ToView(StoredPartUploadReservation reservation)
    {
        if (reservation.Kind is not ("Document" or "Picture") ||
            (reservation.AttachmentId.HasValue != (reservation.ContentFingerprint is not null)) ||
            (reservation.AttachmentId is not null && (reservation.AttachmentId <= 0 || reservation.IsCancelled)))
            throw new InvalidOperationException("The upload reservation has inconsistent persisted state.");
        var status = reservation.IsCancelled ? "Cancelled" : reservation.AttachmentId.HasValue ? "Completed" : "Pending";
        return new PartUploadReservationView(reservation.PartId, reservation.Id, reservation.Kind, status, reservation.AttachmentId);
    }
}
