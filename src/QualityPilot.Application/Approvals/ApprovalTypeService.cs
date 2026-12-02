using QualityPilot.Domain.Entities;
using QualityPilot.Domain.Interfaces;

namespace QualityPilot.Application.Approvals;

public enum ApprovalTypeDeleteResult
{
    Deleted,
    NotFound,
    InUse
}

public class ApprovalTypeService(IApprovalTypeRepository repository)
{
    public async Task<List<ApprovalTypeDto>> GetAllAsync(CancellationToken cancellationToken) =>
        (await repository.GetAllAsync(cancellationToken)).Select(ToDto).ToList();

    public async Task<ApprovalTypeDto?> GetAsync(int id, CancellationToken cancellationToken)
    {
        var approvalType = await repository.GetByIdAsync(id, cancellationToken);
        return approvalType is null ? null : ToDto(approvalType);
    }

    public async Task<ApprovalTypeDto> CreateAsync(ApprovalTypeDetails details, CancellationToken cancellationToken)
    {
        Validate(details);
        var approvalType = new ApprovalType(details.ApprovalName, details.Notes);
        await repository.AddAsync(approvalType, cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return ToDto(approvalType);
    }

    public async Task<bool> UpdateAsync(int id, ApprovalTypeDetails details, CancellationToken cancellationToken)
    {
        Validate(details);
        var approvalType = await repository.GetByIdAsync(id, cancellationToken);
        if (approvalType is null)
        {
            return false;
        }

        approvalType.Update(details.ApprovalName, details.Notes);
        await repository.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<ApprovalTypeDeleteResult> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var approvalType = await repository.GetByIdAsync(id, cancellationToken);
        if (approvalType is null)
        {
            return ApprovalTypeDeleteResult.NotFound;
        }

        if (await repository.HasApprovalsAsync(id, cancellationToken))
        {
            return ApprovalTypeDeleteResult.InUse;
        }

        repository.Remove(approvalType);
        await repository.SaveChangesAsync(cancellationToken);
        return ApprovalTypeDeleteResult.Deleted;
    }

    private static void Validate(ApprovalTypeDetails details)
    {
        if (string.IsNullOrWhiteSpace(details.ApprovalName) || details.ApprovalName.Length > 200 || details.Notes is null)
        {
            throw new ArgumentException("An approval name (maximum 200 characters) and notes are required.");
        }
    }

    private static ApprovalTypeDto ToDto(ApprovalType approvalType) => new(
        approvalType.Id,
        approvalType.ApprovalName,
        approvalType.Notes);
}
