using System.Data;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

/// <summary>Creates, reviews, and applies approved part change requests.</summary>
public sealed class PartChangeRequestService(
    DbContextOptions<ApplicationDbContext> options,
    TimeProvider timeProvider,
    LockedPartChangeService lockedChanges)
{
    /// <summary>Creates an open change request for an approved, locked part.</summary>
    public async Task<PartChangeRequest> CreateAsync(int partId, string message, ApprovalActor actor,
        IEnumerable<string> actorRoles, CancellationToken cancellationToken)
    {
        if (partId <= 0) throw new ArgumentOutOfRangeException(nameof(partId));
        if (string.IsNullOrWhiteSpace(message) || message.Length > 2000)
            throw new ArgumentException("A change request message of at most 2000 characters is required.", nameof(message));
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(actorRoles);
        var roles = actorRoles.ToArray();
        if (!roles.Any(role => new[] { "reader", "editor", "approver", "admin" }.Contains(role, StringComparer.OrdinalIgnoreCase)))
            throw new UnauthorizedAccessException("The user cannot request a part change.");

        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var current = await db.ApprovalSequences.AsNoTracking()
                .SingleOrDefaultAsync(item => item.PartId == partId && item.IsCurrent, cancellationToken)
                ?? throw new InvalidOperationException("Only submitted parts can receive change requests.");
            if (!current.Restore().IsPartLocked)
                throw new InvalidOperationException("Only locked, approved parts can receive change requests.");
            var request = new PartChangeRequest(partId, message, actor.UserId, actor.IdentityProvider,
                actor.UserDetails, timeProvider.GetUtcNow().UtcDateTime);
            db.PartChangeRequests.Add(request);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return request;
        });
    }

    /// <summary>Accepts or declines an open change request.</summary>
    public async Task<PartChangeRequest> ReviewAsync(int requestId, bool accept, string? response,
        ApprovalActor actor, IEnumerable<string> actorRoles, CancellationToken cancellationToken)
    {
        if (requestId <= 0) throw new ArgumentOutOfRangeException(nameof(requestId));
        if (response?.Length > 2000) throw new ArgumentException("A response can be at most 2000 characters.", nameof(response));
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(actorRoles);
        var roles = actorRoles.ToArray();
        if (!roles.Any(role => new[] { "approver", "admin" }.Contains(role, StringComparer.OrdinalIgnoreCase)))
            throw new UnauthorizedAccessException("Only approvers and administrators can review change requests.");

        await using var strategyContext = new ApplicationDbContext(options);
        var strategy = strategyContext.Database.CreateExecutionStrategy();
        var partId = await strategyContext.PartChangeRequests.AsNoTracking().Where(item => item.Id == requestId)
            .Select(item => (int?)item.PartId).SingleOrDefaultAsync(cancellationToken)
            ?? throw new KeyNotFoundException("The change request does not exist.");
        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = new ApplicationDbContext(options);
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            await PartTransactionLock.AcquireAsync(db, partId, cancellationToken);
            var request = await db.PartChangeRequests.SingleOrDefaultAsync(item => item.Id == requestId && item.PartId == partId, cancellationToken)
                ?? throw new KeyNotFoundException("The change request does not exist.");
            request.Review(accept, actor.UserId, actor.IdentityProvider, actor.UserDetails,
                timeProvider.GetUtcNow().UtcDateTime, response);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return request;
        });
    }

    /// <summary>Applies an accepted change request as an administrator.</summary>
    public async Task<Guid?> ApplyAsync(int requestId, Guid submissionId, byte[] sequenceRowVersion,
        ProductPartDetails details, ApprovalActor actor, IEnumerable<string> actorRoles, string? reason,
        CancellationToken cancellationToken)
    {
        if (requestId <= 0) throw new ArgumentOutOfRangeException(nameof(requestId));
        ArgumentNullException.ThrowIfNull(actorRoles);
        var roles = actorRoles.ToArray();
        if (!roles.Contains("admin", StringComparer.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Only administrators can apply accepted change requests.");
        await using var db = new ApplicationDbContext(options);
        var request = await db.PartChangeRequests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken)
            ?? throw new KeyNotFoundException("The change request does not exist.");
        return await lockedChanges.ChangeForRequestAsync(request.PartId, requestId, submissionId, sequenceRowVersion, details,
            actor, roles, reason ?? request.Message, cancellationToken);
    }

    /// <summary>Reads a change request by identifier.</summary>
    public async Task<PartChangeRequest?> GetAsync(int requestId, CancellationToken cancellationToken)
    {
        await using var db = new ApplicationDbContext(options);
        return await db.PartChangeRequests.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == requestId, cancellationToken);
    }

    /// <summary>Lists change requests for a part.</summary>
    public async Task<IReadOnlyList<PartChangeRequest>> GetForPartAsync(int partId, CancellationToken cancellationToken)
    {
        await using var db = new ApplicationDbContext(options);
        return await db.PartChangeRequests.AsNoTracking()
            .Where(item => item.PartId == partId)
            .OrderByDescending(item => item.RequestedAt)
            .ToListAsync(cancellationToken);
    }
}
