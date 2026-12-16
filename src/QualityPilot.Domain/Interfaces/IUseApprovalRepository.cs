using QualityPilot.Domain.Entities;

namespace QualityPilot.Domain.Interfaces;

public interface IUseApprovalRepository
{
    Task<List<UseApproval>> GetAllAsync(CancellationToken cancellationToken);
    Task<UseApproval?> GetByIdAsync(int id, CancellationToken cancellationToken);
    Task<List<ApprovalHistory>> GetHistoryForPartAsync(int partId, CancellationToken cancellationToken);
    Task AddAsync(UseApproval approval, CancellationToken cancellationToken);
    Task AddHistoryAsync(ApprovalHistory history, CancellationToken cancellationToken);
    void Remove(UseApproval approval);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
