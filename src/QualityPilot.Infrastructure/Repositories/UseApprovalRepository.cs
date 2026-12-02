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

    public async Task AddAsync(UseApproval approval, CancellationToken cancellationToken) =>
        await db.UseApprovals.AddAsync(approval, cancellationToken);

    public void Remove(UseApproval approval) => db.UseApprovals.Remove(approval);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
