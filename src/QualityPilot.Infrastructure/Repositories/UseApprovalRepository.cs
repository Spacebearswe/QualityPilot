using Microsoft.EntityFrameworkCore;
using QualityPilot.Domain.Entities;
using QualityPilot.Domain.Interfaces;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Infrastructure.Repositories;

public class UseApprovalRepository(ApplicationDbContext db) : IUseApprovalRepository
{
    public Task<List<UseApproval>> GetAllAsync(CancellationToken cancellationToken) =>
        db.UseApprovals.AsNoTracking().ToListAsync(cancellationToken);

    public Task<UseApproval?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
        db.UseApprovals.FirstOrDefaultAsync(approval => approval.Id == id, cancellationToken);

    public Task<List<ApprovalHistory>> GetHistoryForPartAsync(int partId, CancellationToken cancellationToken) =>
        db.ApprovalHistory.AsNoTracking().Where(history => history.PartId == partId)
            .OrderByDescending(history => history.OccurredAt).ThenByDescending(history => history.Id)
            .ToListAsync(cancellationToken);

    public async Task AddAsync(UseApproval approval, CancellationToken cancellationToken) =>
        await db.UseApprovals.AddAsync(approval, cancellationToken);

    public async Task AddHistoryAsync(ApprovalHistory history, CancellationToken cancellationToken) =>
        await db.ApprovalHistory.AddAsync(history, cancellationToken);

    public void Remove(UseApproval approval) => db.UseApprovals.Remove(approval);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
