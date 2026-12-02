namespace QualityPilot.Domain.Entities;

public class ApprovalType
{
    public int Id { get; private set; }
    public string ApprovalName { get; private set; }
    public string Notes { get; private set; }

    public ApprovalType(string approvalName, string notes)
    {
        ApprovalName = approvalName;
        Notes = notes;
    }

    public void UpdateApprovalName(string approvalName)
    {
        ApprovalName = approvalName;
    }

    public void UpdateNotes(string notes)
    {
        Notes = notes;
    }

    public void Update(string approvalName, string notes)
    {
        ApprovalName = approvalName;
        Notes = notes;
    }
}
