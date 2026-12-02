namespace QualityPilot.Domain.Entities;

public class UseApproval
{
    public int Id { get; private set; }
    public int ApprovalTypeId { get; private set; }
    public DateTime ApprovedAt { get; private set; }
    public string ApprovedBy { get; private set; }
    public string Notes { get; private set; }
    public string DocumentReference { get; private set; }

    public UseApproval(int approvalTypeId, DateTime approvedAt, string approvedBy, string notes, string documentReference)
    {
        ApprovalTypeId = approvalTypeId;
        ApprovedAt = approvedAt;
        ApprovedBy = approvedBy;
        Notes = notes;
        DocumentReference = documentReference;
    }



    public void UpdateApprovedAt(DateTime approvedAt)
    {
        ApprovedAt = approvedAt;
    }

    public void UpdateApprovedBy(string approvedBy)
    {
        ApprovedBy = approvedBy;
    }

    public void UpdateNotes(string notes)
    {
        Notes = notes;
    }

    public void Update(int approvalTypeId, string approvedBy, DateTime approvedAt, string notes, string documentReference)
    {
        ApprovalTypeId = approvalTypeId;
        ApprovedBy = approvedBy;
        ApprovedAt = approvedAt;
        Notes = notes;
        DocumentReference = documentReference;
    }
}
