using QualityPilot.Domain.Entities;

namespace QualityPilot.Functions.Tests;

public sealed class ApprovalCorrectionTests
{
    [Theory]
    [InlineData("Pending")]
    [InlineData("Stop")]
    public void Correct_AdministratorReopensEarlierStep_PreservesLaterStatusesAndLock(string status)
    {
        var sequence = ApprovedSequence();

        var changes = sequence.Correct("applied", status, ["admin"]);
        var restored = ApprovalSequence.Restore(sequence.Capture());

        Assert.Equal(new[] { new ApprovalStepChange("applied", "Ok", status) }, changes);
        Assert.Equal(new[] { status, "Ok", "Ok" }, restored.Steps.Select(step => step.Status));
        Assert.True(restored.IsPartLocked);
        Assert.False(restored.IsUsable);
        restored.Correct("applied", "Ok", ["admin"]);
        Assert.True(restored.IsUsable);
    }

    [Theory]
    [InlineData("Ok")]
    [InlineData("Stop")]
    public void Correct_PendingEarlierStep_ChangesOnlySelectedStep(string status)
    {
        var sequence = NewSequence();

        var changes = sequence.Correct("technical", status, ["admin"]);

        Assert.Equal(new[] { new ApprovalStepChange("technical", "Pending", status) }, changes);
        Assert.Equal(new[] { "Pending", status, "Pending" }, sequence.Steps.Select(step => step.Status));
        Assert.False(sequence.IsPartLocked);
        Assert.Equal(status, ApprovalSequence.Restore(sequence.Capture()).Steps[1].Status);
    }

    [Theory]
    [InlineData("approver")]
    [InlineData("editor")]
    public void Correct_NonAdministrator_RejectsWithoutMutation(string role)
    {
        var sequence = ApprovedSequence();

        Assert.Throws<UnauthorizedAccessException>(() => sequence.Correct("applied", "Stop", [role]));
        Assert.True(sequence.IsUsable);
        Assert.All(sequence.Steps, step => Assert.Equal("Ok", step.Status));
    }

    [Fact]
    public void Correct_LockingStepSetOk_PermanentlyLocksPart()
    {
        var sequence = NewSequence();

        sequence.Correct("applied", "Ok", ["ADMIN"]);
        sequence.Correct("applied", "Pending", ["admin"]);

        Assert.True(sequence.IsPartLocked);
        Assert.False(sequence.IsUsable);
    }

    [Fact]
    public void Correct_SameStatus_DoesNotCreateTransition()
    {
        var sequence = ApprovedSequence();

        Assert.Empty(sequence.Correct("applied", "ok", ["admin"]));
        Assert.True(sequence.IsUsable);
    }

    private static ApprovalSequence NewSequence() => new([
        new ApprovalStepDefinition("applied", "Applied", ["approver", "admin"], true),
        new ApprovalStepDefinition("technical", "Technical", ["approver", "admin"], false),
        new ApprovalStepDefinition("environmental", "Environmental", ["approver", "admin"], false)
    ]);

    private static ApprovalSequence ApprovedSequence()
    {
        var sequence = NewSequence();
        foreach (var key in new[] { "applied", "technical", "environmental" })
        {
            sequence.Decide(key, "Ok", ["approver"]);
        }
        return sequence;
    }
}
