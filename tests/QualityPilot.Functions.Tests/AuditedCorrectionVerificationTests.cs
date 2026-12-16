using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;
using QualityPilot.Infrastructure.Repositories;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class AuditedCorrectionVerificationTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("false", false)]
    [InlineData("TRUE", true)]
    public void Configuration_ValidSetting_ReturnsConfiguredValue(string? setting, bool expected) =>
        Assert.Equal(expected, new AuditedCorrectionVerification(setting).IsEnabled);

    [Theory]
    [InlineData("")]
    [InlineData("yes")]
    public void Configuration_InvalidSetting_Throws(string setting) =>
        Assert.Throws<InvalidOperationException>(() => new AuditedCorrectionVerification(setting));

    [SqlApprovalWorkflowFact]
    public async Task Verification_LatestCorrection_AcceptsOnlyExactContentAcrossWorkflowChecks()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests require the dedicated local approval-lock database.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Source", "", "", "", DateTime.UtcNow);
        var destination = new Product("Destination", "", "", "", DateTime.UtcNow);
        var part = new ProductPart("Original", "", "", "", DateTime.UtcNow);
        part.Products.Add(product);
        db.ProductParts.Add(part);
        db.Products.Add(destination);
        await db.SaveChangesAsync();
        var document = new Document("sheet.pdf", DateTime.UtcNow, "", part.Id);
        document.SetBlob(new DocumentBlob([1, 2], [3], "application/pdf"));
        db.Documents.Add(document);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("admin", "aad", "Administrator");
        var steps = new[] { new ApprovalStepDefinition("applied", "Applied", ["approver"], true),
            new ApprovalStepDefinition("technical", "Technical", ["approver"], false) };
        var submission = await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(part.Id, steps, actor, ["editor"], null, default);
        var sequence = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        await new ApprovalDecisionService(options, TimeProvider.System).DecideAsync(submission, sequence.RowVersion, "applied", "Ok", actor, ["approver"], null, default);
        sequence = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        var token = (await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default))!;
        var corrections = new PartMetadataCorrectionService(options, TimeProvider.System);
        var firstId = Guid.NewGuid();
        var firstDetails = new ProductPartDetails("Corrected", "", "", "", part.ApplicationDate);
        await corrections.CorrectAsync(firstId, part.Id, firstDetails, token, submission, sequence.RowVersion, [product.Id], actor, ["admin"], "Correction", default);
        var first = await db.PartMetadataCorrections.AsNoTracking().SingleAsync(item => item.Id == firstId);
        var secondId = Guid.NewGuid();
        await corrections.CorrectAsync(secondId, part.Id, firstDetails with { Name = "Latest" }, first.AfterToken,
            submission, sequence.RowVersion, [product.Id], actor, ["admin"], "Second correction", default);

        var enabled = new AuditedCorrectionVerification("true");
        var decision = new ApprovalDecisionService(options, TimeProvider.System, enabled);
        var usability = new PartUsabilityService(options, TimeProvider.System, enabled);
        var legacy = new ProductPartService(new ProductPartRepository(db), new ProductRepository(db));
        var link = new LegacyPartProductLinkService(options, legacy, new LegacyPartProductLinkProtection("true"), corrections: enabled);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new PartUsabilityService(options, TimeProvider.System).GetAsync(part.Id, ["reader"], default));
        Assert.False((await usability.GetAsync(part.Id, ["reader"], default)).IsUsable);
        Assert.Equal(LegacyPartProductLinkResult.Completed, await link.ChangeAsync(part.Id, destination.Id, true, default));
        Assert.True(await decision.DecideAsync(submission, sequence.RowVersion, "technical", "Ok", actor, ["approver"], null, default));
        Assert.True((await usability.GetAsync(part.Id, ["reader"], default)).IsUsable);
        Assert.Equal("Original", (await db.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == submission)).Name);

        await db.ProductParts.Where(item => item.Id == part.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "Corrected"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => usability.GetAsync(part.Id, ["reader"], default));
        Assert.Equal(LegacyPartProductLinkResult.SnapshotMismatch, await link.ChangeAsync(part.Id, destination.Id, true, default));
        await db.ProductParts.Where(item => item.Id == part.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "Original"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => usability.GetAsync(part.Id, ["reader"], default));
        await db.ProductParts.Where(item => item.Id == part.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "Latest"));
        await db.Documents.Where(item => item.Id == document.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Notes, "Unaudited"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => usability.GetAsync(part.Id, ["reader"], default));
        Assert.Equal(LegacyPartProductLinkResult.SnapshotMismatch, await link.ChangeAsync(part.Id, destination.Id, true, default));
        await db.Documents.Where(item => item.Id == document.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Notes, ""));
        sequence = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        var successor = await new LockedPartChangeService(options, TimeProvider.System, enabled).ChangeAsync(part.Id,
            submission, sequence.RowVersion, firstDetails with { Name = "New submission" }, actor, ["admin"], "New workflow", default);
        Assert.NotNull(successor);
        Assert.True((await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == successor)).IsCurrent);
        Assert.Equal("New submission", (await db.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == successor)).Name);
        await db.ProductParts.Where(item => item.Id == part.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "Latest"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => usability.GetAsync(part.Id, ["reader"], default));
    }

    [SqlApprovalWorkflowFact]
    public async Task SubmitDraft_CorrectedUnlockedPart_CreatesNewPendingSubmission()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests require the dedicated local approval-lock database.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Before", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("admin", "aad", "Administrator");
        var steps = new[] { new ApprovalStepDefinition("applied", "Applied", ["approver"], true) };
        var submission = await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(part.Id, steps, actor, ["editor"], null, default);
        var sequence = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        var token = (await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default))!;
        var details = new ProductPartDetails("Corrected", "", "", "", part.ApplicationDate);
        await new PartMetadataCorrectionService(options, TimeProvider.System).CorrectAsync(Guid.NewGuid(), part.Id,
            details, token, submission, sequence.RowVersion, [], actor, ["admin"], "Correction", default);
        var draft = await new PartDraftService(options).SaveAsync(part.Id, submission, null, details with { Name = "Draft" }, ["editor"], default);
        var enabled = new AuditedCorrectionVerification("true");
        var successor = await new PartDraftSubmissionService(options, TimeProvider.System, enabled).SubmitAsync(part.Id,
            submission, sequence.RowVersion, draft, steps, actor, ["editor"], null, default);
        Assert.Equal("Draft", (await db.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == successor)).Name);
        Assert.Equal("Pending", (await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == successor)).Restore().Steps.Single().Status);
    }
}
