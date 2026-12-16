using QualityPilot.Domain.Entities;

namespace QualityPilot.Functions.Tests;

public class UseApprovalTests
{
    [Fact]
    public void Constructor_NewApproval_InitializesPendingAndTimestamps()
    {
        var createdAt = new DateTime(2026, 12, 1, 10, 30, 0, DateTimeKind.Utc);

        var approval = new UseApproval(3, 7, "Initial notes", "reference", createdAt);

        Assert.Equal(UseApprovalStatuses.Pending, approval.Status);
        Assert.Equal(createdAt, approval.CreatedAt);
        Assert.Equal(createdAt, approval.ApprovedAt);
        Assert.Equal(string.Empty, approval.ApprovedBy);
    }

    [Theory]
    [InlineData("stop", UseApprovalStatuses.Stop)]
    [InlineData("PENDING", UseApprovalStatuses.Pending)]
    [InlineData(" ok ", UseApprovalStatuses.Ok)]
    public void Normalize_SupportedStatus_ReturnsCanonicalStatus(string status, string expected)
    {
        var result = UseApprovalStatuses.Normalize(status);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void Update_UnsupportedStatus_ThrowsArgumentException()
    {
        var createdAt = new DateTime(2026, 12, 1, 10, 30, 0, DateTimeKind.Utc);
        var approval = new UseApproval(3, 7, "Initial notes", "reference", createdAt);

        Assert.Throws<ArgumentException>(() => approval.Update(
            7,
            "Approved",
            "Reviewer",
            "Updated notes",
            "new-reference",
            createdAt.AddHours(1)));
        Assert.Equal(UseApprovalStatuses.Pending, approval.Status);
        Assert.Equal(createdAt, approval.CreatedAt);
    }

    [Fact]
    public void Update_EnteringOk_RecordsApproverAndConfirmationTime()
    {
        var createdAt = new DateTime(2026, 12, 1, 10, 30, 0, DateTimeKind.Utc);
        var confirmedAt = createdAt.AddHours(1);
        var approval = new UseApproval(3, 7, "Initial notes", "reference", createdAt);

        approval.Update(7, UseApprovalStatuses.Ok, "Reviewer", "Updated notes", "reference", confirmedAt);

        Assert.Equal(UseApprovalStatuses.Ok, approval.Status);
        Assert.Equal("Reviewer", approval.ApprovedBy);
        Assert.Equal(confirmedAt, approval.ApprovedAt);
        Assert.Equal(createdAt, approval.CreatedAt);
    }

    [Fact]
    public void Update_EnteringOkWithoutApprover_ThrowsAndLeavesApprovalUnchanged()
    {
        var createdAt = new DateTime(2026, 12, 1, 10, 30, 0, DateTimeKind.Utc);
        var approval = new UseApproval(3, 7, "Initial notes", "reference", createdAt);

        Assert.Throws<ArgumentException>(() => approval.Update(
            7,
            UseApprovalStatuses.Ok,
            " ",
            "Updated notes",
            "reference",
            createdAt.AddHours(1)));
        Assert.Equal(UseApprovalStatuses.Pending, approval.Status);
        Assert.Equal(string.Empty, approval.ApprovedBy);
        Assert.Equal(createdAt, approval.ApprovedAt);
    }

    [Fact]
    public void Update_LeavingOk_RetainsLastConfirmationAndCreationTime()
    {
        var createdAt = new DateTime(2026, 12, 1, 10, 30, 0, DateTimeKind.Utc);
        var confirmedAt = createdAt.AddHours(1);
        var approval = new UseApproval(3, 7, "Initial notes", "reference", createdAt);
        approval.Update(7, UseApprovalStatuses.Ok, "Reviewer", "Confirmed", "reference", confirmedAt);

        approval.Update(7, UseApprovalStatuses.Pending, null, "Reopened", "reference", confirmedAt.AddHours(1));

        Assert.Equal(UseApprovalStatuses.Pending, approval.Status);
        Assert.Equal("Reviewer", approval.ApprovedBy);
        Assert.Equal(confirmedAt, approval.ApprovedAt);
        Assert.Equal(createdAt, approval.CreatedAt);
    }
}
