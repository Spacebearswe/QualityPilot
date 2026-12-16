using QualityPilot.Domain.Entities;

namespace QualityPilot.Functions.Tests;

public class ApprovalSequenceTests
{
    private static readonly string[] Approver = ["approver"];
    private static readonly string[] Admin = ["admin"];

    [Fact]
    public void Decide_StepsApprovedInOrder_PartBecomesUsableAndLocked()
    {
        var sequence = CreateSequence();

        sequence.Decide("applied", "Ok", Approver);
        Assert.True(sequence.IsPartLocked);
        Assert.False(sequence.IsUsable);
        sequence.Decide("technical", "Ok", Admin);
        Assert.False(sequence.IsUsable);
        sequence.Decide("environmental", "Ok", Approver);

        Assert.True(sequence.IsUsable);
        Assert.Equal(new[] { "Ok", "Ok", "Ok" }, sequence.Steps.Select(step => step.Status));
    }

    [Fact]
    public void Decide_PreviousStepPending_RejectsOutOfOrderDecision()
    {
        var sequence = CreateSequence();

        Assert.Throws<InvalidOperationException>(() => sequence.Decide("technical", "Ok", Admin));
        Assert.All(sequence.Steps, step => Assert.Equal("Pending", step.Status));
        Assert.False(sequence.IsPartLocked);
    }

    [Fact]
    public void Decide_UserWithoutReviewRole_RejectsDecision()
    {
        var sequence = CreateSequence();

        Assert.Throws<UnauthorizedAccessException>(() => sequence.Decide("applied", "Ok", ["editor"]));
        Assert.Equal("Pending", sequence.Steps[0].Status);
        Assert.False(sequence.IsPartLocked);
    }

    [Fact]
    public void Decide_PreviousApprovalWithdrawn_ResetsLaterApprovalsAndRemainsLocked()
    {
        var sequence = FullyApproved();

        var changes = sequence.Decide("applied", "Stop", Approver);

        Assert.Equal(new[]
        {
            new ApprovalStepChange("applied", "Ok", "Stop"),
            new ApprovalStepChange("technical", "Ok", "Pending"),
            new ApprovalStepChange("environmental", "Ok", "Pending")
        }, changes);
        Assert.True(sequence.IsPartLocked);
        Assert.False(sequence.IsUsable);
    }

    [Theory]
    [InlineData("editor")]
    [InlineData("ADMIN")]
    public void CreateForDraftSubmission_UnlockedAuthorizedUser_CapturesNewPendingConfiguration(string role)
    {
        var original = CreateSequence();
        original.Decide("applied", "Stop", Approver);
        var definitions = new List<ApprovalStepDefinition>
        {
            new("review", "New review", ["quality"], true),
            new("final", "Final review", ["admin"], false)
        };

        var successor = original.CreateForDraftSubmission(definitions, [role]);
        definitions.Clear();

        Assert.False(successor.IsPartLocked);
        Assert.False(successor.IsUsable);
        Assert.Equal(new[] { "review", "final" }, successor.Steps.Select(step => step.Definition.Key));
        Assert.Equal(new[] { "quality" }, successor.Steps[0].Definition.ReviewerRoles);
        Assert.All(successor.Steps, step => Assert.Equal("Pending", step.Status));
        Assert.Equal("Stop", original.Steps[0].Status);
        Assert.Equal("applied", original.Steps[0].Definition.Key);
    }

    [Theory]
    [InlineData("reader")]
    [InlineData("approver")]
    public void CreateForDraftSubmission_UnauthorizedRole_RejectsWithoutChangingOriginal(string role)
    {
        var original = CreateSequence();
        Assert.Throws<UnauthorizedAccessException>(() => original.CreateForDraftSubmission(
            [new ApprovalStepDefinition("review", "Review", ["approver"], true)], [role]));
        Assert.All(original.Steps, step => Assert.Equal("Pending", step.Status));
    }

    [Fact]
    public void CreateForDraftSubmission_LockedOrInvalidConfiguration_Rejects()
    {
        var locked = FullyApproved();
        locked.Correct("applied", "Pending", Admin);
        var definitions = new[] { new ApprovalStepDefinition("review", "Review", ["approver"], true) };
        Assert.Throws<InvalidOperationException>(() => locked.CreateForDraftSubmission(definitions, Admin));
        Assert.True(locked.IsPartLocked);
        var unlocked = CreateSequence();
        Assert.Throws<ArgumentNullException>(() => unlocked.CreateForDraftSubmission(null!, Admin));
        Assert.Throws<ArgumentNullException>(() => unlocked.CreateForDraftSubmission(definitions, null!));
        Assert.Throws<ArgumentException>(() => unlocked.CreateForDraftSubmission([], Admin));
        Assert.Throws<ArgumentException>(() => unlocked.CreateForDraftSubmission(
            [new ApprovalStepDefinition("review", "Review", ["approver"], false)], Admin));
        Assert.False(unlocked.IsPartLocked);
        Assert.All(unlocked.Steps, step => Assert.Equal("Pending", step.Status));
    }

    [Fact]
    public void ResetForPartChange_Administrator_ResetsAllStepsAndRemainsLocked()
    {
        var sequence = FullyApproved();

        var changes = sequence.ResetForPartChange(Admin);

        Assert.Equal(3, changes.Count);
        Assert.All(changes, change => Assert.Equal("Pending", change.NewStatus));
        Assert.All(sequence.Steps, step => Assert.Equal("Pending", step.Status));
        Assert.True(sequence.IsPartLocked);
        Assert.False(sequence.IsUsable);
    }

    [Fact]
    public void ResetForPartChange_NonAdministrator_RejectsAndPreservesDecisions()
    {
        var sequence = FullyApproved();

        Assert.Throws<UnauthorizedAccessException>(() => sequence.ResetForPartChange(Approver));
        Assert.True(sequence.IsUsable);
        Assert.All(sequence.Steps, step => Assert.Equal("Ok", step.Status));
    }

    [Fact]
    public void Constructor_ConfigurationChangedAfterCreation_PreservesCapturedSequence()
    {
        var roles = new List<string> { "approver" };
        var definitions = new List<ApprovalStepDefinition> { new("applied", "Applied", roles, true) };
        var sequence = new ApprovalSequence(definitions);
        roles.Add("editor");
        definitions.Add(new ApprovalStepDefinition("technical", "Technical", ["admin"], false));

        Assert.Single(sequence.Steps);
        Assert.Throws<UnauthorizedAccessException>(() => sequence.Decide("applied", "Ok", ["editor"]));
        sequence.Decide("applied", "Ok", Approver);
        Assert.True(sequence.IsUsable);
    }

    [Fact]
    public void Constructor_DuplicateStepKeys_RejectsSequence()
    {
        var definitions = new[]
        {
            new ApprovalStepDefinition("applied", "Applied", Approver, true),
            new ApprovalStepDefinition("APPLIED", "Second", Admin, false)
        };

        Assert.Throws<ArgumentException>(() => new ApprovalSequence(definitions));
    }

    private static ApprovalSequence CreateSequence() => new([
        new ApprovalStepDefinition("applied", "Applied", ["approver", "admin"], true),
        new ApprovalStepDefinition("technical", "Technical", ["approver", "admin"], false),
        new ApprovalStepDefinition("environmental", "Environmental", ["approver", "admin"], false)
    ]);

    private static ApprovalSequence FullyApproved()
    {
        var sequence = CreateSequence();
        sequence.Decide("applied", "Ok", Approver);
        sequence.Decide("technical", "Ok", Approver);
        sequence.Decide("environmental", "Ok", Approver);
        return sequence;
    }
}
