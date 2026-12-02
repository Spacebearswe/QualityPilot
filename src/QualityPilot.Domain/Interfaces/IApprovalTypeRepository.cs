using QualityPilot.Domain.Entities;

namespace QualityPilot.Domain.Interfaces;

public interface IApprovalTypeRepository
{
    Task<List<ApprovalType>> GetAllAsync(CancellationToken cancellationToken);
    Task<ApprovalType?> GetByIdAsync(int id, CancellationToken cancellationToken);
    Task<bool> HasApprovalsAsync(int id, CancellationToken cancellationToken);
    Task AddAsync(ApprovalType approvalType, CancellationToken cancellationToken);
    void Remove(ApprovalType approvalType);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
