using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public class ApprovalSequencePersistenceTests
{
    [Fact]
    public void Restore_StoredSequence_PreservesStepsDecisionsAndPermanentLock()
    {
        var sequence = CreateSequence();
        sequence.Decide("applied", "Ok", ["approver"]);
        sequence.Decide("technical", "Ok", ["admin"]);
        sequence.ResetForPartChange(["admin"]);
        var stored = new StoredApprovalSequence(Guid.NewGuid(), 3, sequence);

        var restored = stored.Restore();

        Assert.True(restored.IsPartLocked);
        Assert.False(restored.IsUsable);
        Assert.Equal(new[] { "applied", "technical" }, restored.Steps.Select(step => step.Definition.Key));
        Assert.Equal(new[] { "Pending", "Pending" }, restored.Steps.Select(step => step.Status));
        Assert.Equal(new[] { "approver", "admin" }, restored.Steps[0].Definition.ReviewerRoles);
        restored.Decide("applied", "Ok", ["approver"]);
        Assert.Equal("Pending", sequence.Steps[0].Status);
    }

    [Fact]
    public void Restore_LaterApprovalRetainedAfterCorrection_PreservesStatusAndIsNotUsable()
    {
        var state = CreateSequence().Capture();
        state.Steps[1] = state.Steps[1] with { Status = "Ok" };

        var sequence = ApprovalSequence.Restore(state);

        Assert.Equal("Ok", sequence.Steps[1].Status);
        Assert.False(sequence.IsUsable);
    }

    [Fact]
    public void Restore_ApprovedLockingStepWithoutLock_RejectsInconsistentState()
    {
        var state = CreateSequence().Capture();
        state.Steps[0] = state.Steps[0] with { Status = "Ok" };

        Assert.Throws<ArgumentException>(() => ApprovalSequence.Restore(state));
    }

    [Fact]
    public void Update_ChangedSequence_ReplacesStoredState()
    {
        var sequence = CreateSequence();
        var stored = new StoredApprovalSequence(Guid.NewGuid(), 3, sequence);
        sequence.Decide("applied", "Ok", ["admin"]);

        stored.Update(sequence);

        var restored = stored.Restore();
        Assert.True(restored.IsPartLocked);
        Assert.Equal("Ok", restored.Steps[0].Status);
        Assert.Equal("Pending", restored.Steps[1].Status);
    }

    [Fact]
    public void Update_PreviouslyLockedSequenceCannotBeUnlocked_RejectsChange()
    {
        var sequence = CreateSequence();
        sequence.Decide("applied", "Ok", ["admin"]);
        var stored = new StoredApprovalSequence(Guid.NewGuid(), 3, sequence);

        Assert.Throws<InvalidOperationException>(() => stored.Update(CreateSequence()));
        Assert.True(stored.Restore().IsPartLocked);
    }

    [Fact]
    public void Update_DifferentConfiguration_RejectsChange()
    {
        var stored = new StoredApprovalSequence(Guid.NewGuid(), 3, CreateSequence());
        var changed = new ApprovalSequence([new ApprovalStepDefinition("applied", "Renamed", ["admin"], true)]);

        Assert.Throws<InvalidOperationException>(() => stored.Update(changed));
        Assert.Equal("Applied", stored.Restore().Steps[0].Definition.Name);
    }

    [Fact]
    public void CreateSuccessorForLockedChange_Administrator_PreservesHistoricalStatusesAndLocksPendingSuccessor()
    {
        var sequence = CreateSequence();
        sequence.Decide("applied", "Ok", ["approver"]);
        sequence.Decide("technical", "Ok", ["approver"]);
        var original = new StoredApprovalSequence(Guid.NewGuid(), 3, sequence);

        var successor = original.CreateSuccessorForLockedChange(Guid.NewGuid(), ["admin"]);

        Assert.False(original.IsCurrent);
        Assert.True(successor.IsCurrent);
        Assert.Equal(new[] { "Ok", "Ok" }, original.Restore().Steps.Select(step => step.Status));
        Assert.Equal(new[] { "Pending", "Pending" }, successor.Restore().Steps.Select(step => step.Status));
        Assert.True(successor.Restore().IsPartLocked);
        Assert.False(successor.Restore().IsUsable);
        Assert.Throws<InvalidOperationException>(() => original.Update(sequence));
        Assert.Throws<InvalidOperationException>(() => original.CreateSuccessorForLockedChange(Guid.NewGuid(), ["admin"]));
    }

    [Fact]
    public void CreateSuccessorForLockedChange_UnauthorizedOrUnlocked_DoesNotSupersede()
    {
        var unlocked = new StoredApprovalSequence(Guid.NewGuid(), 3, CreateSequence());
        Assert.Throws<InvalidOperationException>(() => unlocked.CreateSuccessorForLockedChange(Guid.NewGuid(), ["admin"]));
        Assert.True(unlocked.IsCurrent);

        var sequence = CreateSequence();
        sequence.Decide("applied", "Ok", ["approver"]);
        var locked = new StoredApprovalSequence(Guid.NewGuid(), 3, sequence);
        Assert.Throws<UnauthorizedAccessException>(() => locked.CreateSuccessorForLockedChange(Guid.NewGuid(), ["approver"]));
        Assert.Throws<ArgumentException>(() => locked.CreateSuccessorForLockedChange(locked.Id, ["admin"]));
        Assert.Throws<ArgumentException>(() => locked.CreateSuccessorForLockedChange(Guid.Empty, ["admin"]));
        Assert.True(locked.IsCurrent);
        Assert.Equal("Ok", locked.Restore().Steps[0].Status);
    }

    [Fact]
    public void CreateSuccessorForDraftSubmission_CurrentUnlockedSequence_PreservesHistoricalState()
    {
        var sequence = CreateSequence();
        sequence.Decide("applied", "Stop", ["approver"]);
        var original = new StoredApprovalSequence(Guid.NewGuid(), 3, sequence);
        var successorId = Guid.NewGuid();
        var definitions = new[] { new ApprovalStepDefinition("new", "New review", ["quality"], true) };

        var successor = original.CreateSuccessorForDraftSubmission(successorId, definitions, ["editor"]);

        Assert.False(original.IsCurrent);
        Assert.Equal("Stop", original.Restore().Steps[0].Status);
        Assert.True(successor.IsCurrent);
        Assert.Equal(successorId, successor.Id);
        Assert.Equal(3, successor.PartId);
        Assert.Equal("new", Assert.Single(successor.Restore().Steps).Definition.Key);
        Assert.Equal("Pending", Assert.Single(successor.Restore().Steps).Status);
        Assert.False(successor.Restore().IsPartLocked);
        Assert.Throws<InvalidOperationException>(() => original.CreateSuccessorForDraftSubmission(Guid.NewGuid(), definitions, ["editor"]));
    }

    [Fact]
    public void CreateSuccessorForDraftSubmission_InvalidRequests_DoNotSupersede()
    {
        var original = new StoredApprovalSequence(Guid.NewGuid(), 3, CreateSequence());
        var definitions = new[] { new ApprovalStepDefinition("new", "New review", ["quality"], true) };
        Assert.Throws<ArgumentException>(() => original.CreateSuccessorForDraftSubmission(Guid.Empty, definitions, ["editor"]));
        Assert.Throws<ArgumentException>(() => original.CreateSuccessorForDraftSubmission(original.Id, definitions, ["editor"]));
        Assert.Throws<UnauthorizedAccessException>(() => original.CreateSuccessorForDraftSubmission(Guid.NewGuid(), definitions, ["reader"]));
        Assert.Throws<ArgumentException>(() => original.CreateSuccessorForDraftSubmission(Guid.NewGuid(), [], ["editor"]));
        Assert.True(original.IsCurrent);
        Assert.All(original.Restore().Steps, step => Assert.Equal("Pending", step.Status));

        var lockedSequence = CreateSequence();
        lockedSequence.Decide("applied", "Ok", ["approver"]);
        var locked = new StoredApprovalSequence(Guid.NewGuid(), 3, lockedSequence);
        Assert.Throws<InvalidOperationException>(() => locked.CreateSuccessorForDraftSubmission(Guid.NewGuid(), definitions, ["admin"]));
        Assert.True(locked.IsCurrent);
        Assert.True(locked.Restore().IsPartLocked);
    }

    [Fact]
    public void MigrationScript_CurrentVersion_EnforcesSingleCurrentAndProtectsHistory()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=OfflineOnly;Trusted_Connection=True;TrustServerCertificate=True").Options;
        using var db = new ApplicationDbContext(options);
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261214160000_AddApprovalCorrectionMarker", "20261214170000_AddCurrentApprovalVersion");
        var down = migrator.GenerateScript("20261214170000_AddCurrentApprovalVersion", "20261214160000_AddApprovalCorrectionMarker");

        Assert.Contains("CREATE UNIQUE INDEX [IX_ApprovalSequences_PartId]", up);
        Assert.Contains("WHERE [IsCurrent] = 1", up);
        Assert.Contains("Multiple approval sequences exist", up);
        Assert.Contains("Cannot remove version information", down);
    }

    [Fact]
    public void MigrationScript_SequenceSchema_ContainsConcurrencyAndRetention()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=OfflineOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var db = new ApplicationDbContext(options);
        var migrations = db.GetService<IMigrationsAssembly>().Migrations;
        Assert.Contains("20261214120000_AddApprovalSequences", migrations.Keys);
        var sql = db.GetService<IMigrator>().GenerateScript("20261214105000_AddApprovalHistory", "20261214120000_AddApprovalSequences");
        Assert.Contains("CREATE TABLE [ApprovalSequences]", sql);
        Assert.Contains("[RowVersion] rowversion NOT NULL", sql);
        Assert.DoesNotContain("FOREIGN KEY", sql);
        var entity = db.Model.FindEntityType(typeof(StoredApprovalSequence))!;
        var rowVersion = entity.FindProperty(nameof(StoredApprovalSequence.RowVersion))!;
        Assert.True(rowVersion.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, rowVersion.ValueGenerated);
    }

    private static ApprovalSequence CreateSequence() => new([
        new ApprovalStepDefinition("applied", "Applied", ["approver", "admin"], true),
        new ApprovalStepDefinition("technical", "Technical", ["approver", "admin"], false)
    ]);
}
