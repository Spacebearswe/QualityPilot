using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class PartMetadataCorrectionTests
{
    [SqlApprovalWorkflowFact]
    public async Task CorrectAsync_SubmittedSharedPart_RecordsExceptionWithoutChangingApprovals()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests require the dedicated local approval-lock database.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection, sql => sql.EnableRetryOnFailure()).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var first = new Product("First", "", "", "", DateTime.UtcNow);
        var second = new Product("Second", "", "", "", DateTime.UtcNow);
        var part = new ProductPart("Original", "Old description", "Old maker", "Old designation", DateTime.UtcNow);
        part.Products.Add(first);
        part.Products.Add(second);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("admin-id", "aad", "Administrator");
        var submission = await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(part.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true),
             new ApprovalStepDefinition("technical", "Technical", ["approver"], false)], actor, ["editor"], null, default);
        var version = (await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission)).RowVersion;
        await new ApprovalDecisionService(options, TimeProvider.System).DecideAsync(submission, version, "applied", "Ok", actor, ["approver"], null, default);
        var stored = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        var token = (await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default))!;
        var details = new ProductPartDetails("Corrected", "New description", "New maker", "New designation", part.ApplicationDate.AddDays(1));
        var productIds = new[] { first.Id, second.Id };
        var service = new PartMetadataCorrectionService(options, TimeProvider.System);
        var operation = Guid.NewGuid();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CorrectAsync(operation, part.Id, details, token, submission, stored.RowVersion, productIds, actor, ["editor"], "Typo", default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.CorrectAsync(operation, part.Id, details, token, submission, stored.RowVersion, [first.Id], actor, ["admin"], "Typo", default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.CorrectAsync(operation, part.Id, details, token, submission, new byte[8], productIds, actor, ["admin"], "Typo", default));
        Assert.Equal(operation, await service.CorrectAsync(operation, part.Id, details, token, submission, stored.RowVersion, productIds, actor, ["admin"], "Typo", default));
        Assert.Equal(operation, await service.CorrectAsync(operation, part.Id, details, token, submission, stored.RowVersion, productIds, actor, ["admin"], "Typo", default));
        await Assert.ThrowsAsync<PartCorrectionConflictException>(() => service.CorrectAsync(operation, part.Id, details, token, submission, stored.RowVersion, productIds, actor, ["admin"], "Different reason", default));
        var current = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        Assert.Equal(stored.RowVersion, current.RowVersion);
        Assert.Equal(stored.StateJson, current.StateJson);
        Assert.Equal("Ok", current.Restore().Steps.First().Status);
        Assert.Equal("Pending", current.Restore().Steps.Last().Status);
        var original = await db.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == submission);
        Assert.Equal("Original", original.Name);
        Assert.Equal("Corrected", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        var audit = await db.PartMetadataCorrections.AsNoTracking().SingleAsync(item => item.Id == operation);
        Assert.Equal(submission, audit.SubmissionId);
        Assert.Equal("admin-id", audit.UserId);
        Assert.Equal("Typo", audit.Reason);
        Assert.Equal(token, audit.BeforeToken);
        Assert.NotEqual(audit.BeforeToken, audit.AfterToken);
        Assert.Equal(productIds, JsonSerializer.Deserialize<int[]>(audit.ProductIdsJson));
        Assert.Equal("Original", JsonSerializer.Deserialize<ProductPartDetails>(audit.BeforeJson)!.Name);
        Assert.Equal("Corrected", JsonSerializer.Deserialize<ProductPartDetails>(audit.AfterJson)!.Name);
        Assert.Equal(1, await db.PartMetadataCorrections.CountAsync(item => item.PartId == part.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new ApprovalDecisionService(options, TimeProvider.System)
            .DecideAsync(submission, current.RowVersion, "technical", "Ok", actor, ["approver"], null, default));
        var nextDetails = details with { Name = "Corrected twice" };
        await service.CorrectAsync(Guid.NewGuid(), part.Id, nextDetails, audit.AfterToken, submission, current.RowVersion, productIds, actor, ["admin"], "Second typo", default);
        Assert.Equal(2, await db.PartMetadataCorrections.CountAsync(item => item.PartId == part.Id));
        Assert.Equal("Corrected twice", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        await db.ProductParts.Where(item => item.Id == part.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "Corrected"));
        var driftToken = (await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default))!;
        await Assert.ThrowsAsync<PartCorrectionConflictException>(() => service.CorrectAsync(Guid.NewGuid(), part.Id, nextDetails, driftToken,
            submission, current.RowVersion, productIds, actor, ["admin"], "Cannot accept drift", default));
        Assert.Equal(2, await db.PartMetadataCorrections.CountAsync(item => item.PartId == part.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task CorrectAsync_SaveFailure_RollsBackPartAndAudit()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests require the dedicated local approval-lock database.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Before rollback", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var token = (await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default))!;
        var failOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection)
            .AddInterceptors(new FailAfterSaveInterceptor()).Options;
        var service = new PartMetadataCorrectionService(failOptions, TimeProvider.System);
        var actor = new ApprovalActor("admin", "aad", "Administrator");
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CorrectAsync(Guid.NewGuid(), part.Id,
            new ProductPartDetails("After rollback", "", "", "", part.ApplicationDate), token, null, null, [], actor, ["admin"], "Test", default));
        Assert.Equal("Before rollback", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        Assert.False(await db.PartMetadataCorrections.AnyAsync(item => item.PartId == part.Id));
    }

    private sealed class FailAfterSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default) => throw new InvalidOperationException("Injected failure after writes.");
    }
}
