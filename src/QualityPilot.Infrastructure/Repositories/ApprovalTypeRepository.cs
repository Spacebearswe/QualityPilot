using Microsoft.EntityFrameworkCore;
using QualityPilot.Domain.Entities;
using QualityPilot.Domain.Interfaces;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Infrastructure.Repositories;

public class ApprovalTypeRepository(ApplicationDbContext db) : IApprovalTypeRepository
{
    public Task<List<ApprovalType>> GetAllAsync(CancellationToken cancellationToken) =>
        db.ApprovalTypes.AsNoTracking().ToListAsync(cancellationToken);

    public Task<ApprovalType?> GetByIdAsync(int id, CancellationToken cancellationToken) =>
        db.ApprovalTypes.FirstOrDefaultAsync(approvalType => approvalType.Id == id, cancellationToken);

    public Task<bool> HasApprovalsAsync(int id, CancellationToken cancellationToken) =>
        db.UseApprovals.AnyAsync(approval => approval.ApprovalTypeId == id, cancellationToken);

    public async Task AddAsync(ApprovalType approvalType, CancellationToken cancellationToken) =>
        await db.ApprovalTypes.AddAsync(approvalType, cancellationToken);

    public void Remove(ApprovalType approvalType) => db.ApprovalTypes.Remove(approvalType);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
