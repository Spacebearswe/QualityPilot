using QualityPilot.Domain.Entities;
using QualityPilot.Domain.Interfaces;

namespace QualityPilot.Application.Approvals;

public class UseApprovalService(IUseApprovalRepository repository, IApprovalTypeRepository approvalTypeRepository, IProductPartRepository partRepository)
{
    public async Task<List<UseApprovalDto>> GetAllAsync(CancellationToken cancellationToken) =>
        (await repository.GetAllAsync(cancellationToken)).Select(ToDto).ToList();

    public async Task<List<ApprovalHistoryDto>?> GetPartHistoryAsync(int partId, CancellationToken cancellationToken)
    {
        if (await partRepository.GetByIdAsync(partId, cancellationToken) is null)
        {
            return null;
        }

        return (await repository.GetHistoryForPartAsync(partId, cancellationToken)).Select(history => new ApprovalHistoryDto(
            history.Id, history.ApprovalAuditId, history.ApprovalTypeId, history.EventType, history.PreviousStatus,
            history.NewStatus, history.OccurredAt, history.UserId, history.IdentityProvider, history.UserDetails, history.Reason)).ToList();
    }

    public async Task<UseApprovalDto?> GetAsync(int id, CancellationToken cancellationToken)
    {
        var approval = await repository.GetByIdAsync(id, cancellationToken);
        return approval is null ? null : ToDto(approval);
    }

    public async Task<UseApprovalDto> CreateAsync(CreateUseApprovalDetails details, ApprovalActor actor, CancellationToken cancellationToken)
    {
        Validate(details);
        ValidateActor(actor);
        await EnsureApprovalTypeExistsAsync(details.ApprovalTypeId, cancellationToken);
        if (await partRepository.GetByIdAsync(details.PartId, cancellationToken) is null)
        {
            throw new ArgumentException("The specified part does not exist.");
        }

        var now = DateTime.UtcNow;
        var approval = new UseApproval(details.PartId, details.ApprovalTypeId, details.Notes, details.DocumentReference, now);
        await repository.AddAsync(approval, cancellationToken);
        await repository.AddHistoryAsync(NewHistory(approval, "Created", null, actor, details.Reason, now), cancellationToken);
        await repository.SaveChangesAsync(cancellationToken);
        return ToDto(approval);
    }

    public async Task<bool> UpdateAsync(int id, UpdateUseApprovalDetails details, ApprovalActor actor, CancellationToken cancellationToken)
    {
        Validate(details);
        ValidateActor(actor);
        var approval = await repository.GetByIdAsync(id, cancellationToken);
        if (approval is null)
        {
            return false;
        }
        if (approval.PartId is null)
        {
            throw new ArgumentException("This legacy approval has no part. Recreate it for a part before changing it.");
        }

        var previousStatus = approval.Status;
        var now = DateTime.UtcNow;
        approval.Update(details.ApprovalTypeId, details.Status, actor.UserDetails, details.Notes, details.DocumentReference, now);
        if (previousStatus != approval.Status)
        {
            await repository.AddHistoryAsync(NewHistory(approval, "StatusChanged", previousStatus, actor, details.Reason, now), cancellationToken);
        }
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

    private static void Validate(CreateUseApprovalDetails details)
    {
        if (details.PartId <= 0 || details.ApprovalTypeId <= 0 || details.Notes is null ||
            details.DocumentReference is null || details.DocumentReference.Length > 500 || details.Reason?.Length > 2000)
        {
            throw new ArgumentException("A valid approval type, notes, and document reference are required.");
        }
    }

    private static void Validate(UpdateUseApprovalDetails details)
    {
        UseApprovalStatuses.Normalize(details.Status);
        if (details.ApprovalTypeId <= 0 || details.Notes is null ||
            details.DocumentReference is null || details.DocumentReference.Length > 500 || details.Reason?.Length > 2000)
        {
            throw new ArgumentException("A valid approval type, status, notes, document reference, and reason are required.");
        }
    }

    private static void ValidateActor(ApprovalActor actor)
    {
        if (actor is null || string.IsNullOrWhiteSpace(actor.UserId) || actor.UserId.Length > 200 ||
            string.IsNullOrWhiteSpace(actor.IdentityProvider) || actor.IdentityProvider.Length > 100 ||
            string.IsNullOrWhiteSpace(actor.UserDetails) || actor.UserDetails.Length > 200)
        {
            throw new ArgumentException("A valid authenticated user identity is required.");
        }
    }

    private static ApprovalHistory NewHistory(UseApproval approval, string eventType, string? previousStatus,
        ApprovalActor actor, string? reason, DateTime now) => new(
            approval.AuditId, approval.PartId!.Value, approval.ApprovalTypeId, eventType, previousStatus,
            approval.Status, now, actor.UserId, actor.IdentityProvider, actor.UserDetails, reason);

    private static UseApprovalDto ToDto(UseApproval approval) => new(
        approval.Id,
        approval.PartId,
        approval.ApprovalTypeId,
        approval.Status,
        approval.CreatedAt,
        approval.ApprovedAt,
        approval.ApprovedBy,
        approval.Notes,
        approval.DocumentReference);
}
