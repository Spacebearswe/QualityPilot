using QualityPilot.Domain.Entities;
using QualityPilot.Domain.Interfaces;

namespace QualityPilot.Application.Approvals;

public class UseApprovalService(IUseApprovalRepository repository, IApprovalTypeRepository approvalTypeRepository)
{
    public async Task<List<UseApprovalDto>> GetAllAsync(CancellationToken cancellationToken) =>
        (await repository.GetAllAsync(cancellationToken)).Select(ToDto).ToList();

    public async Task<UseApprovalDto?> GetAsync(int id, CancellationToken cancellationToken)
    {
        var approval = await repository.GetByIdAsync(id, cancellationToken);
        return approval is null ? null : ToDto(approval);
    }

    public async Task<UseApprovalDto> CreateAsync(UseApprovalDetails details, CancellationToken cancellationToken)
    {
        Validate(details);
        await EnsureApprovalTypeExistsAsync(details.ApprovalTypeId, cancellationToken);

        var approval = new UseApproval(
            details.ApprovalTypeId,
            details.ApprovedAt,
            details.ApprovedBy,
            details.Notes,
            details.DocumentReference);
        await repository.AddAsync(approval, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return ToDto(approval);
    }

    public async Task<bool> UpdateAsync(int id, UseApprovalDetails details, CancellationToken cancellationToken)
    {
        Validate(details);
        await EnsureApprovalTypeExistsAsync(details.ApprovalTypeId, cancellationToken);

        var approval = await repository.GetByIdAsync(id, cancellationToken);
        if (approval is null)
        {
            return false;
        }

        approval.Update(
            details.ApprovalTypeId,
            details.ApprovedBy,
            details.ApprovedAt,
            details.Notes,
            details.DocumentReference);
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var approval = await repository.GetByIdAsync(id, cancellationToken);
        if (approval is null)
        {
            return false;
        }

        repository.Remove(approval);
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    private async Task EnsureApprovalTypeExistsAsync(int approvalTypeId, CancellationToken cancellationToken)
    {
        if (await approvalTypeRepository.GetByIdAsync(approvalTypeId, cancellationToken) is null)
        {
            throw new ArgumentException("The specified approval type does not exist.");
        }
    }

    private static void Validate(UseApprovalDetails details)
    {
        if (details.ApprovalTypeId <= 0 || details.ApprovedAt == default ||
            string.IsNullOrWhiteSpace(details.ApprovedBy) || details.ApprovedBy.Length > 200 ||
            details.Notes is null || details.DocumentReference is null || details.DocumentReference.Length > 500)
        {
            throw new ArgumentException("A valid approval type, approval date, approver, notes, and document reference are required.");
        }
    }

    private static UseApprovalDto ToDto(UseApproval approval) => new(
        approval.Id,
        approval.ApprovalTypeId,
        approval.ApprovedAt,
        approval.ApprovedBy,
        approval.Notes,
        approval.DocumentReference);
}
