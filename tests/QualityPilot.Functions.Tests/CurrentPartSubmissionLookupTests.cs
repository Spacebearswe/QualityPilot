using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class CurrentPartSubmissionLookupTests
{
    [SqlApprovalWorkflowFact]
    public async Task GetAsync_MissingUnsubmittedAndSupersededParts_ReturnsCurrentState()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
        {
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        }
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Lookup part", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var lookup = new CurrentPartSubmissionLookup(db);
        Assert.Null(await lookup.GetAsync(int.MaxValue, default));
        var unsubmitted = await lookup.GetAsync(part.Id, default);
        Assert.NotNull(unsubmitted);
        Assert.Equal(part.Id, unsubmitted.PartId);
        Assert.Null(unsubmitted.Submission);

        var definitions = new[] { new ApprovalStepDefinition("applied", "Applied", ["approver", "admin"], true) };
        var actor = new ApprovalActor("lookup-user", "test", "Lookup user");
        var firstId = await new PartSubmissionService(options, TimeProvider.System)
            .SubmitAsync(part.Id, definitions, actor, ["editor"], null, default);
        var first = await lookup.GetAsync(part.Id, default);
        Assert.NotNull(first?.Submission);
        Assert.Equal(firstId, first.Submission.Id);
        Assert.True(first.Submission.IsCurrent);
        Assert.Equal(8, first.Submission.RowVersion.Length);
        Assert.Equal("Pending", Assert.Single(first.Submission.Restore().Steps).Status);

        var original = await db.ApprovalSequences.SingleAsync(item => item.Id == firstId);
        var successorId = Guid.NewGuid();
        var successor = original.CreateSuccessorForDraftSubmission(successorId, definitions, ["editor"]);
        await db.SaveChangesAsync();
        db.ApprovalSequences.Add(successor);
        await db.SaveChangesAsync();
        var current = await lookup.GetAsync(part.Id, default);
        Assert.NotNull(current?.Submission);
        Assert.Equal(successorId, current.Submission.Id);
        Assert.True(current.Submission.IsCurrent);
        Assert.NotEqual(firstId, current.Submission.Id);
    }
}
