using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public class ApprovalDecisionServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
    private static readonly ApprovalActor Actor = new("reviewer-1", "aad", "Alice");
    private static readonly byte[] Version = [1, 2, 3, 4, 5, 6, 7, 8];

    [Fact]
    public void DecisionAudit_DownstreamReset_RetainsTransitionActorAndReason()
    {
        var operation = Guid.NewGuid();
        var submission = Guid.NewGuid();
        var audit = new ApprovalDecisionAudit(operation, submission, 3,
            new ApprovalStepChange("technical", "Ok", "Pending"), Actor, Now, "Reopened");

        Assert.Equal(operation, audit.OperationId);
        Assert.Equal(submission, audit.SubmissionId);
        Assert.Equal(3, audit.PartId);
        Assert.Equal("technical", audit.StepKey);
        Assert.Equal("Ok", audit.PreviousStatus);
        Assert.Equal("Pending", audit.NewStatus);
        Assert.Equal("reviewer-1", audit.UserId);
        Assert.Equal("aad", audit.IdentityProvider);
        Assert.Equal("Alice", audit.UserDetails);
        Assert.Equal("Reopened", audit.Reason);
        Assert.Equal(Now, audit.OccurredAt);
    }

    [Fact]
    public void DecisionAudit_UnchangedStatus_RejectsTransition()
    {
        Assert.Throws<ArgumentException>(() => new ApprovalDecisionAudit(Guid.NewGuid(), Guid.NewGuid(), 3,
            new ApprovalStepChange("applied", "OK", "ok"), Actor, Now, null));
    }

    [Fact]
    public async Task DecideAsync_InvalidRowVersion_RejectsBeforeDatabaseAccess()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(() => service.DecideAsync(Guid.NewGuid(), [1], "applied", "Ok", Actor, ["approver"], null, default));
    }

    [Fact]
    public async Task DecideAsync_InvalidActor_RejectsBeforeDatabaseAccess()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(() => service.DecideAsync(Guid.NewGuid(), Version, "applied", "Ok", new ApprovalActor("", "aad", "Alice"), ["approver"], null, default));
    }

    [Fact]
    public async Task DecideAsync_InvalidStatus_RejectsBeforeDatabaseAccess()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentException>(() => service.DecideAsync(Guid.NewGuid(), Version, "applied", "Approved", Actor, ["approver"], null, default));
    }

    [Fact]
    public void MigrationScript_DecisionAudit_ContainsRetentionAndIdentity()
    {
        using var db = CreateContext();
        var sql = db.GetService<IMigrator>().GenerateScript("20261214140000_AddPartSubmissionAudits", "20261214150000_AddApprovalDecisionAudits");

        Assert.Contains("CREATE TABLE [ApprovalDecisionAudits]", sql);
        Assert.Contains("[PreviousStatus] nvarchar(50) NOT NULL", sql);
        Assert.Contains("[NewStatus] nvarchar(50) NOT NULL", sql);
        Assert.Contains("[UserId] nvarchar(200) NOT NULL", sql);
        Assert.DoesNotContain("ON DELETE CASCADE", sql);
        var foreignKey = Assert.Single(db.Model.FindEntityType(typeof(ApprovalDecisionAudit))!.GetForeignKeys());
        Assert.Equal(new[] { "SubmissionId", "PartId" }, foreignKey.Properties.Select(property => property.Name));
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
    }

    private static ApplicationDbContext CreateContext() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlServer("Server=localhost;Database=OfflineOnly;Trusted_Connection=True;TrustServerCertificate=True").Options);

    private static ApprovalDecisionService CreateService() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlServer("Server=localhost;Database=OfflineOnly;Trusted_Connection=True;TrustServerCertificate=True").Options, TimeProvider.System);
}
