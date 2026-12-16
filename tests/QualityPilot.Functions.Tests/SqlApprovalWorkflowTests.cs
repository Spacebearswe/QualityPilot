using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public sealed class SqlApprovalWorkflowFactAttribute : FactAttribute
{
    public SqlApprovalWorkflowFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")))
        {
            Skip = "Set QUALITYPILOT_TEST_SQL_CONNECTION to a dedicated disposable database to run SQL integration tests.";
        }
    }
}

[Collection("SQL approval workflow")]
public sealed class SqlApprovalWorkflowTests
{
    [SqlApprovalWorkflowFact]
    public async Task SubmitDraft_AttachmentChanges_AtomicallyRetainsHistoryAndRejectsConflicts()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (!string.Equals(target.InitialCatalog, "QualityPilot_CopilotApprovalLock_20261214", StringComparison.Ordinal) ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection, sql => sql.EnableRetryOnFailure()).Options;
        var noWaitOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).AddInterceptors(new NoWaitPartLockInterceptor()).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Submitted", "Original", "Maker", "Model", DateTime.UtcNow);
        var product = new Product("Shared product", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var document = new Document("baseline.pdf", DateTime.UtcNow, "original notes", part.Id, 12, 13, product.Id);
        document.SetBlob(new DocumentBlob([1, 2], [3], "application/pdf"));
        var picture = new Picture("baseline.png", DateTime.UtcNow, "picture notes", part.Id, 14, 15, product.Id);
        picture.SetBlob(new PictureBlob([4], [5], "image/png"));
        var retained = new Document("retained.pdf", DateTime.UtcNow, "", part.Id);
        retained.SetBlob(new DocumentBlob([6], [7], "application/pdf"));
        db.Documents.AddRange(document, retained);
        db.Pictures.Add(picture);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("submitter", "test", "Submitter");
        var steps = new[] { new ApprovalStepDefinition("applied", "Applied", ["approver", "admin"], true) };
        var initial = await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(part.Id, steps, actor, ["editor"], null, default);
        var drafts = new PartDraftService(options);
        var details = new ProductPartDetails("Draft", "New", "Maker", "Model", part.ApplicationDate);
        var draftVersion = await drafts.SaveAsync(part.Id, initial, null, details, ["editor"], default);
        var sequenceVersion = (await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == initial)).RowVersion;
        var service = new PartDraftSubmissionService(options, TimeProvider.System);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SubmitAsync(part.Id, initial, sequenceVersion, draftVersion, steps, actor, ["reader"], null, default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.SubmitAsync(part.Id, initial, new byte[8], draftVersion, steps, actor, ["editor"], null, default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.SubmitAsync(part.Id, initial, sequenceVersion, new byte[8], steps, actor, ["editor"], null, default));
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id, () => new PartDraftSubmissionService(noWaitOptions, TimeProvider.System)
            .SubmitAsync(part.Id, initial, sequenceVersion, draftVersion, steps, actor, ["editor"], null, default));
        var addition = new StoredDraftAttachment(Guid.NewGuid(), "Picture", "draft.png", "new picture", "image/png", [7], [8]);
        var addedDocument = new StoredDraftAttachment(Guid.NewGuid(), "Document", "draft.pdf", "new document", "application/pdf", [9], [10]);
        draftVersion = await drafts.AddAttachmentAsync(part.Id, initial, draftVersion, addition, ["editor"], default);
        draftVersion = await drafts.AddAttachmentAsync(part.Id, initial, draftVersion, addedDocument, ["editor"], default);
        draftVersion = await drafts.SetBaselineAttachmentRemovedAsync(part.Id, initial, draftVersion, "Document", document.Id, true, ["editor"], default);
        draftVersion = await drafts.SetBaselineAttachmentRemovedAsync(part.Id, initial, draftVersion, "Picture", picture.Id, true, ["editor"], default);
        await db.ProductParts.Where(item => item.Id == part.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "Drift"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(part.Id, initial, sequenceVersion, draftVersion, steps, actor, ["editor"], null, default));
        await db.ProductParts.Where(item => item.Id == part.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "Submitted"));
        var failOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).AddInterceptors(new FailPartChangeSaveInterceptor()).Options;
        await Assert.ThrowsAsync<InvalidOperationException>(() => new PartDraftSubmissionService(failOptions, TimeProvider.System)
            .SubmitAsync(part.Id, initial, sequenceVersion, draftVersion, steps, actor, ["editor"], null, default));
        Assert.True((await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == initial)).IsCurrent);
        Assert.Equal("Submitted", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        var rolledBackDraft = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        Assert.Equal(draftVersion, rolledBackDraft.RowVersion);
        Assert.Equal(2, rolledBackDraft.AddedAttachments.Count);
        Assert.Equal(2, rolledBackDraft.RemovedAttachments.Count);
        Assert.Equal(part.Id, (await db.Documents.AsNoTracking().SingleAsync(item => item.Id == document.Id)).PartId);
        Assert.Equal(part.Id, (await db.Pictures.AsNoTracking().SingleAsync(item => item.Id == picture.Id)).PartId);
        Assert.Equal(2, await db.Documents.AsNoTracking().CountAsync(item => item.PartId == part.Id));
        Assert.Single(await db.PartSubmissionAudits.AsNoTracking().Where(item => item.PartId == part.Id).ToListAsync());
        var next = await service.SubmitAsync(part.Id, initial, sequenceVersion, draftVersion, steps, actor, ["editor"], "Revised", default);
        Assert.Null(await drafts.GetAsync(part.Id, ["editor"], default));
        Assert.False((await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == initial)).IsCurrent);
        var successor = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == next);
        Assert.True(successor.IsCurrent);
        Assert.False(successor.Restore().IsPartLocked);
        Assert.Equal("Pending", Assert.Single(successor.Restore().Steps).Status);
        Assert.Equal("Draft", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        var snapshot = await db.PartSubmissionSnapshots.AsNoTracking().Include(item => item.Attachments).SingleAsync(item => item.Id == next);
        Assert.Equal("Draft", snapshot.Name);
        Assert.Equal(3, snapshot.Attachments.Count);
        Assert.Equal(new byte[] { 6 }, snapshot.Attachments.Single(item => item.Kind == "Document" && item.SourceId == retained.Id).GetOriginalBytes());
        var newDocument = snapshot.Attachments.Single(item => item.Name == "draft.pdf");
        Assert.Equal("Document", newDocument.Kind);
        Assert.Equal("new document", newDocument.Notes);
        Assert.Equal(new byte[] { 9 }, newDocument.GetOriginalBytes());
        Assert.Equal(new byte[] { 10 }, newDocument.GetThumbnailBytes());
        var newPicture = snapshot.Attachments.Single(item => item.Name == "draft.png");
        Assert.Equal("Picture", newPicture.Kind);
        Assert.Equal("new picture", newPicture.Notes);
        Assert.Equal(new byte[] { 7 }, newPicture.GetOriginalBytes());
        Assert.Equal(new byte[] { 8 }, newPicture.GetThumbnailBytes());
        var unlinkedDocument = await db.Documents.AsNoTracking().Include(item => item.Blob).SingleAsync(item => item.Id == document.Id);
        Assert.Null(unlinkedDocument.PartId);
        Assert.Equal(product.Id, unlinkedDocument.ProductId);
        Assert.Equal(12, unlinkedDocument.ReplaceDocumentId);
        Assert.Equal(13, unlinkedDocument.ReplacedByDocumentId);
        Assert.Equal(new byte[] { 1, 2 }, unlinkedDocument.Blob!.OriginalBytes);
        var unlinkedPicture = await db.Pictures.AsNoTracking().Include(item => item.Blob).SingleAsync(item => item.Id == picture.Id);
        Assert.Null(unlinkedPicture.PartId);
        Assert.Equal(product.Id, unlinkedPicture.ProductId);
        Assert.Equal(14, unlinkedPicture.ReplacePictureId);
        Assert.Equal(15, unlinkedPicture.ReplacedByPictureId);
        Assert.Equal(new byte[] { 4 }, unlinkedPicture.Blob!.OriginalBytes);
        var originalSnapshot = await db.PartSubmissionSnapshots.AsNoTracking().Include(item => item.Attachments).SingleAsync(item => item.Id == initial);
        Assert.Equal("Submitted", originalSnapshot.Name);
        Assert.Equal(3, originalSnapshot.Attachments.Count);
        Assert.Equal(new byte[] { 1, 2 }, originalSnapshot.Attachments.Single(item => item.Kind == "Document" && item.SourceId == document.Id).GetOriginalBytes());
        var audit = await db.PartSubmissionAudits.AsNoTracking().SingleAsync(item => item.SubmissionId == next);
        Assert.Equal(initial, audit.PreviousSubmissionId);
        Assert.Equal("submitter", audit.UserId);
        Assert.Equal("Revised", audit.Reason);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.SubmitAsync(part.Id, initial, sequenceVersion, draftVersion, steps, actor, ["editor"], null, default));
        var nextDraft = await drafts.SaveAsync(part.Id, next, null, details, ["editor"], default);
        await new ApprovalDecisionService(options, TimeProvider.System).DecideAsync(next, successor.RowVersion, "applied", "Ok", actor, ["approver"], null, default);
        var locked = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == next);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(part.Id, next, locked.RowVersion, nextDraft, steps, actor, ["admin"], null, default));
        Assert.Equal(nextDraft, Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["admin"], default)).RowVersion);
    }

    [SqlApprovalWorkflowFact]
    public async Task SubmitAsync_ReusedRequestId_ReturnsOriginalAndRejectsConflicts()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (!string.Equals(target.InitialCatalog, "QualityPilot_CopilotApprovalLock_20261214", StringComparison.Ordinal) ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
        {
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        }
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Retry part", "", "", "", DateTime.UtcNow);
        var otherPart = new ProductPart("Other part", "", "", "", DateTime.UtcNow);
        db.ProductParts.AddRange(part, otherPart);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("retry-user", "test", "Retry user");
        var steps = new[] { new ApprovalStepDefinition("applied", "Applied", ["approver", "admin"], true) };
        var service = new PartSubmissionService(options, TimeProvider.System, new LegacyAttachmentProtection("true"));
        var requestId = Guid.NewGuid();

        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(part.Id, steps, actor, ["editor"], null, default, Guid.Empty));
        var results = await Task.WhenAll(
            service.SubmitAsync(part.Id, steps, actor, ["editor"], "Submit", default, requestId),
            service.SubmitAsync(part.Id, steps, actor, ["editor"], "Submit", default, requestId));
        Assert.All(results, result => Assert.Equal(requestId, result));
        Assert.Single(await db.ApprovalSequences.AsNoTracking().Where(item => item.PartId == part.Id).ToListAsync());
        Assert.Single(await db.PartSubmissionAudits.AsNoTracking().Where(item => item.PartId == part.Id).ToListAsync());
        Assert.Single(await db.PartSubmissionSnapshots.AsNoTracking().Where(item => item.PartId == part.Id).ToListAsync());
        Assert.Equal(requestId, await service.SubmitAsync(part.Id, steps, actor, ["editor"], "Submit", default, requestId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SubmitAsync(part.Id, steps, actor, ["reader"], "Submit", default, requestId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(part.Id, steps, new ApprovalActor("other", "test", "Other"), ["editor"], "Submit", default, requestId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(part.Id, steps, actor, ["editor"], "Different", default, requestId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(otherPart.Id, steps, actor, ["editor"], "Submit", default, requestId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(part.Id, steps, actor, ["editor"], "Submit", default, Guid.NewGuid()));
        Assert.False(await db.ApprovalSequences.AsNoTracking().AnyAsync(item => item.PartId == otherPart.Id));

        var lookup = new PartContentTokenLookup(options, TimeProvider.System);
        Assert.Null(await lookup.GetAsync(int.MaxValue, default));
        var firstToken = (await lookup.GetAsync(otherPart.Id, default))!;
        var unguarded = new PartSubmissionService(options, TimeProvider.System, new LegacyAttachmentProtection("false"));
        var protectionError = await Assert.ThrowsAsync<InvalidOperationException>(() => unguarded.SubmitAsync(otherPart.Id, steps, actor, ["editor"], null, default, Guid.NewGuid(), firstToken));
        Assert.Contains("require legacy attachment protection", protectionError.Message);
        var missingProtection = new PartSubmissionService(options, TimeProvider.System);
        await Assert.ThrowsAsync<InvalidOperationException>(() => missingProtection.SubmitAsync(otherPart.Id, steps, actor, ["editor"], null, default, Guid.NewGuid(), firstToken));
        Assert.False(await db.ApprovalSequences.AsNoTracking().AnyAsync(item => item.PartId == otherPart.Id));
        await db.ProductParts.Where(item => item.Id == otherPart.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "Changed"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(otherPart.Id, steps, actor, ["editor"], null, default, Guid.NewGuid(), firstToken));
        Assert.False(await db.ApprovalSequences.AsNoTracking().AnyAsync(item => item.PartId == otherPart.Id));
        var metadataToken = (await lookup.GetAsync(otherPart.Id, default))!;
        Assert.NotEqual(firstToken, metadataToken);
        var document = new Document("sheet.pdf", DateTime.UtcNow, "", otherPart.Id);
        document.SetBlob(new DocumentBlob([1, 2], [3], "application/pdf"));
        db.Documents.Add(document);
        await db.SaveChangesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(otherPart.Id, steps, actor, ["editor"], null, default, Guid.NewGuid(), metadataToken));
        var savedToken = (await lookup.GetAsync(otherPart.Id, default))!;
        Assert.NotEqual(metadataToken, savedToken);
        var contentRequest = Guid.NewGuid();
        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(otherPart.Id, steps, actor, ["editor"], null, default, contentRequest, "invalid"));
        Assert.Equal(contentRequest, await service.SubmitAsync(otherPart.Id, steps, actor, ["editor"], null, default, contentRequest, savedToken));
        await db.ProductParts.Where(item => item.Id == otherPart.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "Later change"));
        Assert.Equal(contentRequest, await unguarded.SubmitAsync(otherPart.Id, steps, actor, ["editor"], null, default, contentRequest, savedToken));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(otherPart.Id, steps, actor, ["editor"], null, default, contentRequest, metadataToken));
        Assert.Single(await db.PartSubmissionAudits.AsNoTracking().Where(item => item.PartId == otherPart.Id).ToListAsync());
    }

    [SqlApprovalWorkflowFact]
    public async Task SubmitAndReview_ConcurrentReviewVersion_StoresSnapshotAndRejectsStaleDecision()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (!string.Equals(target.InitialCatalog, "QualityPilot_CopilotApprovalLock_20261214", StringComparison.Ordinal) ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
        {
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        }
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection, sql => sql.EnableRetryOnFailure()).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("SQL test part", "Initial", "Maker", "Model", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var auditLookup = new WorkflowAuditLookup(db);
        Assert.Null(await auditLookup.GetAsync(int.MaxValue, default));
        Assert.Empty((await auditLookup.GetAsync(part.Id, default))!);
        var usability = new PartUsabilityService(options, TimeProvider.System);
        Assert.Equal(new PartUsability(null, false), await usability.GetAsync(part.Id, ["reader"], default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => usability.GetAsync(int.MaxValue, ["reader"], default));
        var document = new Document("sheet.pdf", DateTime.UtcNow, "", part.Id);
        document.SetBlob(new DocumentBlob([1, 2, 3], [4], "application/pdf"));
        db.Documents.Add(document);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("test-user", "test", "SQL test reviewer");
        var steps = new[]
        {
            new ApprovalStepDefinition("applied", "Applied", ["approver", "admin"], true),
            new ApprovalStepDefinition("technical", "Technical", ["approver", "admin"], false),
            new ApprovalStepDefinition("environmental", "Environmental", ["approver", "admin"], false)
        };
        var submitter = new PartSubmissionService(options, TimeProvider.System);
        var noWaitOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection).AddInterceptors(new NoWaitPartLockInterceptor()).Options;
        var competingSubmitter = new PartSubmissionService(noWaitOptions, TimeProvider.System);
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id,
            () => competingSubmitter.SubmitAsync(part.Id, steps, actor, ["editor"], null, default));
        Assert.False(await db.ApprovalSequences.AnyAsync(item => item.PartId == part.Id));
        var id = await submitter.SubmitAsync(part.Id, steps, actor, ["editor"], null, default);
        Assert.Equal(new PartUsability(id, false), await usability.GetAsync(part.Id, ["EDITOR"], default));
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id,
            () => new PartUsabilityService(noWaitOptions, TimeProvider.System).GetAsync(part.Id, ["reader"], default));
        await using var read = new ApplicationDbContext(options);
        var stored = await read.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == id);
        var version = stored.RowVersion.ToArray();
        var snapshot = await read.PartSubmissionSnapshots.AsNoTracking().Include(item => item.Attachments).SingleAsync(item => item.Id == id);
        Assert.Equal("SQL test part", snapshot.Name);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(snapshot.Attachments).GetOriginalBytes());
        Assert.Equal("test-user", (await read.PartSubmissionAudits.SingleAsync(item => item.SubmissionId == id)).UserId);

        var drafts = new PartDraftService(options);
        Assert.Null(await drafts.GetAsync(part.Id, ["editor"], default));
        var draftDetails = new ProductPartDetails("First draft", "Draft description", "Maker", "Model", part.ApplicationDate);
        var competingDrafts = new PartDraftService(noWaitOptions);
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id,
            () => competingDrafts.SaveAsync(part.Id, id, null, draftDetails, ["editor"], default));
        Assert.False(await read.PartDrafts.AnyAsync(item => item.PartId == part.Id));
        var draftVersion = await drafts.SaveAsync(part.Id, id, null, draftDetails, ["editor"], default);
        var revisedDetails = draftDetails with { Name = "Revised draft" };
        var revisedVersion = await drafts.SaveAsync(part.Id, id, draftVersion, revisedDetails, ["editor"], default);
        Assert.NotEqual(draftVersion, revisedVersion);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.SaveAsync(part.Id, id, draftVersion, draftDetails, ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.SaveAsync(part.Id, id, null, draftDetails, ["editor"], default));
        Assert.Equal("Revised draft", (await read.PartDrafts.AsNoTracking().SingleAsync(item => item.PartId == part.Id)).Name);
        Assert.Equal("SQL test part", (await read.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        Assert.Equal("SQL test part", (await read.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == id)).Name);
        Assert.Equal(version, (await read.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == id)).RowVersion);
        Assert.Single(await read.PartSubmissionAudits.AsNoTracking().Where(item => item.PartId == part.Id).ToListAsync());
        var draftView = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["EDITOR"], default));
        Assert.Equal(part.Id, draftView.PartId);
        Assert.Equal(id, draftView.SubmissionId);
        Assert.True(draftView.IsCurrentSubmission);
        Assert.Equal(revisedDetails, draftView.Details);
        Assert.Equal(revisedVersion, draftView.RowVersion);
        var returnedVersion = draftView.RowVersion;
        returnedVersion[0] ^= 0xff;
        Assert.Equal(revisedVersion, draftView.RowVersion);
        Assert.Equal("SQL test part", draftView.Baseline.Name);
        var baselineAttachment = Assert.Single(draftView.Baseline.Attachments);
        Assert.Equal("sheet.pdf", baselineAttachment.Name);
        Assert.Equal(new byte[] { 1, 2, 3 }, baselineAttachment.GetOriginalBytes());
        Assert.Equal(new byte[] { 4 }, baselineAttachment.GetThumbnailBytes());
        Assert.Equal(document.Id, Assert.Single(draftView.RetainedAttachments).SourceId);
        Assert.Empty(draftView.AddedAttachments);
        var addition = new StoredDraftAttachment(Guid.NewGuid(), "Picture", "draft.png", "draft notes", "image/png", [7, 8], [9]);
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id,
            () => competingDrafts.AddAttachmentAsync(part.Id, id, revisedVersion, addition, ["editor"], default));
        var failDraftOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection).AddInterceptors(new FailAfterDraftAttachmentSaveInterceptor()).Options;
        await Assert.ThrowsAsync<InvalidOperationException>(() => new PartDraftService(failDraftOptions)
            .AddAttachmentAsync(part.Id, id, revisedVersion, addition, ["editor"], default));
        var afterRollback = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        Assert.Empty(afterRollback.AddedAttachments);
        Assert.Equal(revisedVersion, afterRollback.RowVersion);
        var attachmentVersion = await drafts.AddAttachmentAsync(part.Id, id, revisedVersion, addition, ["editor"], default);
        Assert.NotEqual(revisedVersion, attachmentVersion);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.AddAttachmentAsync(part.Id, id, revisedVersion, addition, ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.SaveAsync(part.Id, id, revisedVersion, draftDetails, ["editor"], default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => drafts.AddAttachmentAsync(part.Id, id, attachmentVersion, addition, ["editor"], default));
        var withAddition = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        var storedAddition = Assert.Single(withAddition.AddedAttachments);
        Assert.Equal(addition.Id, storedAddition.Id);
        Assert.Equal("draft.png", storedAddition.Name);
        Assert.Equal(new byte[] { 7, 8 }, storedAddition.GetOriginalBytes());
        Assert.Equal(new byte[] { 9 }, storedAddition.GetThumbnailBytes());
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(withAddition.Baseline.Attachments).GetOriginalBytes());
        Assert.Single(await read.Documents.Where(item => item.PartId == part.Id).ToListAsync());
        Assert.Empty(await read.Pictures.Where(item => item.PartId == part.Id).ToListAsync());
        Assert.Equal(version, (await read.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == id)).RowVersion);
        Assert.Single(await read.PartSubmissionAudits.AsNoTracking().Where(item => item.PartId == part.Id).ToListAsync());

        var removable = new StoredDraftAttachment(Guid.NewGuid(), "Document", "extra.pdf", "", "application/pdf", [5], [6]);
        var beforeRemove = await drafts.AddAttachmentAsync(part.Id, id, attachmentVersion, removable, ["editor"], default);
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id,
            () => competingDrafts.RemoveAttachmentAsync(part.Id, id, beforeRemove, removable.Id, ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.RemoveAttachmentAsync(part.Id, id, attachmentVersion, removable.Id, ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.RemoveAttachmentAsync(part.Id, id, beforeRemove, Guid.NewGuid(), ["editor"], default));
        var otherPart = new ProductPart("Other part", "", "", "", part.ApplicationDate);
        db.ProductParts.Add(otherPart);
        await db.SaveChangesAsync();
        var otherDocument = new Document("baseline.pdf", DateTime.UtcNow, "", otherPart.Id);
        otherDocument.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        var otherPicture = new Picture("baseline.png", DateTime.UtcNow, "", otherPart.Id);
        otherPicture.SetBlob(new PictureBlob([3], [4], "image/png"));
        db.Documents.Add(otherDocument);
        db.Pictures.Add(otherPicture);
        await db.SaveChangesAsync();
        for (var attempts = 0; otherDocument.Id != otherPicture.Id && attempts < 50; attempts++)
        {
            if (otherDocument.Id < otherPicture.Id)
            {
                otherDocument = new Document("baseline.pdf", DateTime.UtcNow, "", otherPart.Id);
                otherDocument.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
                db.Documents.Add(otherDocument);
            }
            else
            {
                otherPicture = new Picture("baseline.png", DateTime.UtcNow, "", otherPart.Id);
                otherPicture.SetBlob(new PictureBlob([3], [4], "image/png"));
                db.Pictures.Add(otherPicture);
            }
            await db.SaveChangesAsync();
        }
        Assert.Equal(otherDocument.Id, otherPicture.Id);
        var otherSubmission = await submitter.SubmitAsync(otherPart.Id, steps, actor, ["editor"], null, default);
        var otherVersion = await drafts.SaveAsync(otherPart.Id, otherSubmission, null, draftDetails, ["editor"], default);
        otherVersion = await drafts.SetBaselineAttachmentRemovedAsync(otherPart.Id, otherSubmission, otherVersion, "Document", otherDocument.Id, true, ["editor"], default);
        var kindPreview = Assert.IsType<PartDraftView>(await drafts.GetAsync(otherPart.Id, ["editor"], default));
        Assert.DoesNotContain(kindPreview.RetainedAttachments, item => item.Kind == "Document" && item.SourceId == otherDocument.Id);
        Assert.Contains(kindPreview.RetainedAttachments, item => item.Kind == "Picture" && item.SourceId == otherPicture.Id);
        var otherAddition = new StoredDraftAttachment(Guid.NewGuid(), "Document", "other.pdf", "", "application/pdf", [3], [4]);
        await drafts.AddAttachmentAsync(otherPart.Id, otherSubmission, otherVersion, otherAddition, ["editor"], default);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.RemoveAttachmentAsync(part.Id, id, beforeRemove, otherAddition.Id, ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.UpdateAttachmentMetadataAsync(part.Id, id, beforeRemove, otherAddition.Id, "wrong.pdf", "", ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.UpdateAttachmentMetadataAsync(part.Id, id, attachmentVersion, addition.Id, "stale.png", "", ["editor"], default));
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id,
            () => competingDrafts.UpdateAttachmentMetadataAsync(part.Id, id, beforeRemove, addition.Id, "edited.png", "edited notes", ["editor"], default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new PartDraftService(failDraftOptions)
            .UpdateAttachmentMetadataAsync(part.Id, id, beforeRemove, addition.Id, "edited.png", "edited notes", ["editor"], default));
        var afterEditRollback = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        Assert.Equal(beforeRemove, afterEditRollback.RowVersion);
        Assert.Equal("draft.png", afterEditRollback.AddedAttachments.Single(item => item.Id == addition.Id).Name);
        var beforeEdit = beforeRemove;
        beforeRemove = await drafts.UpdateAttachmentMetadataAsync(part.Id, id, beforeEdit, addition.Id, "edited.png", "edited notes", ["admin"], default);
        Assert.NotEqual(beforeEdit, beforeRemove);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.RemoveAttachmentAsync(part.Id, id, beforeEdit, removable.Id, ["editor"], default));
        var editedView = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        var editedAttachment = editedView.AddedAttachments.Single(item => item.Id == addition.Id);
        Assert.Equal("edited.png", editedAttachment.Name);
        Assert.Equal("edited notes", editedAttachment.Notes);
        Assert.Equal("Picture", editedAttachment.Kind);
        Assert.Equal("image/png", editedAttachment.ContentType);
        Assert.Equal(new byte[] { 7, 8 }, editedAttachment.GetOriginalBytes());
        Assert.Equal(new byte[] { 9 }, editedAttachment.GetThumbnailBytes());
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.ReplaceAttachmentContentAsync(part.Id, id, beforeEdit, addition.Id, "Picture", "image/png", [10], [11], ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.ReplaceAttachmentContentAsync(part.Id, id, beforeRemove, otherAddition.Id, "Document", "application/pdf", [10], [11], ["editor"], default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => drafts.ReplaceAttachmentContentAsync(part.Id, id, beforeRemove, addition.Id, "Document", "application/pdf", [10], [11], ["editor"], default));
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id,
            () => competingDrafts.ReplaceAttachmentContentAsync(part.Id, id, beforeRemove, addition.Id, "Picture", "image/webp", [10, 11], [12], ["editor"], default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new PartDraftService(failDraftOptions)
            .ReplaceAttachmentContentAsync(part.Id, id, beforeRemove, addition.Id, "Picture", "image/webp", [10, 11], [12], ["editor"], default));
        var afterContentRollback = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        Assert.Equal(beforeRemove, afterContentRollback.RowVersion);
        Assert.Equal(new byte[] { 7, 8 }, afterContentRollback.AddedAttachments.Single(item => item.Id == addition.Id).GetOriginalBytes());
        var beforeContent = beforeRemove;
        var replacement = new byte[] { 10, 11 };
        var replacementThumbnail = new byte[] { 12 };
        beforeRemove = await drafts.ReplaceAttachmentContentAsync(part.Id, id, beforeContent, addition.Id, "Picture", "image/webp", replacement, replacementThumbnail, ["admin"], default);
        replacement[0] = 99;
        replacementThumbnail[0] = 99;
        Assert.NotEqual(beforeContent, beforeRemove);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.UpdateAttachmentMetadataAsync(part.Id, id, beforeContent, addition.Id, "stale.png", "", ["editor"], default));
        var afterContent = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        var replacedAttachment = afterContent.AddedAttachments.Single(item => item.Id == addition.Id);
        Assert.Equal("edited.png", replacedAttachment.Name);
        Assert.Equal("edited notes", replacedAttachment.Notes);
        Assert.Equal("Picture", replacedAttachment.Kind);
        Assert.Equal("image/webp", replacedAttachment.ContentType);
        Assert.Equal(new byte[] { 10, 11 }, replacedAttachment.GetOriginalBytes());
        Assert.Equal(new byte[] { 12 }, replacedAttachment.GetThumbnailBytes());
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(afterContent.Baseline.Attachments).GetOriginalBytes());
        var otherView = Assert.IsType<PartDraftView>(await drafts.GetAsync(otherPart.Id, ["editor"], default));
        Assert.Equal("other.pdf", Assert.Single(otherView.AddedAttachments).Name);
        Assert.Equal(new byte[] { 3 }, Assert.Single(otherView.AddedAttachments).GetOriginalBytes());
        var failRemoveOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection).AddInterceptors(new FailDraftRemovalSaveInterceptor()).Options;
        await Assert.ThrowsAsync<InvalidOperationException>(() => new PartDraftService(failRemoveOptions)
            .RemoveAttachmentAsync(part.Id, id, beforeRemove, removable.Id, ["editor"], default));
        var afterRemovalRollback = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        Assert.Equal(beforeRemove, afterRemovalRollback.RowVersion);
        Assert.Contains(afterRemovalRollback.AddedAttachments, item => item.Id == removable.Id && item.GetOriginalBytes().SequenceEqual(new byte[] { 5 }));
        attachmentVersion = await drafts.RemoveAttachmentAsync(part.Id, id, beforeRemove, removable.Id, ["admin"], default);
        Assert.NotEqual(beforeRemove, attachmentVersion);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.RemoveAttachmentAsync(part.Id, id, beforeRemove, removable.Id, ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.RemoveAttachmentAsync(part.Id, id, attachmentVersion, removable.Id, ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.SaveAsync(part.Id, id, beforeRemove, draftDetails, ["editor"], default));
        var afterRemoval = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        Assert.Equal(addition.Id, Assert.Single(afterRemoval.AddedAttachments).Id);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(afterRemoval.Baseline.Attachments).GetOriginalBytes());
        Assert.Equal(new byte[] { 1, 2, 3 }, (await read.DocumentBlobs.AsNoTracking().SingleAsync(item => item.DocumentId == document.Id)).OriginalBytes);
        Assert.Equal(version, (await read.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == id)).RowVersion);
        Assert.Single(await read.PartSubmissionAudits.AsNoTracking().Where(item => item.PartId == part.Id).ToListAsync());
        Assert.Empty(afterRemoval.RemovedAttachments);
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id,
            () => competingDrafts.SetBaselineAttachmentRemovedAsync(part.Id, id, attachmentVersion, "Document", document.Id, true, ["editor"], default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => drafts.SetBaselineAttachmentRemovedAsync(part.Id, id, attachmentVersion, "Picture", document.Id, true, ["editor"], default));
        var failMarkerOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection).AddInterceptors(new FailAfterMarkerSaveInterceptor()).Options;
        await Assert.ThrowsAsync<InvalidOperationException>(() => new PartDraftService(failMarkerOptions)
            .SetBaselineAttachmentRemovedAsync(part.Id, id, attachmentVersion, "Document", document.Id, true, ["editor"], default));
        var afterMarkerRollback = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        Assert.Empty(afterMarkerRollback.RemovedAttachments);
        Assert.Equal(attachmentVersion, afterMarkerRollback.RowVersion);
        var beforeMarker = attachmentVersion;
        attachmentVersion = await drafts.SetBaselineAttachmentRemovedAsync(part.Id, id, attachmentVersion, "Document", document.Id, true, ["editor"], default);
        Assert.NotEqual(beforeMarker, attachmentVersion);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.SetBaselineAttachmentRemovedAsync(part.Id, id, beforeMarker, "Document", document.Id, false, ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.SetBaselineAttachmentRemovedAsync(part.Id, id, attachmentVersion, "Document", document.Id, true, ["editor"], default));
        var excluded = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        var marker = Assert.Single(excluded.RemovedAttachments);
        Assert.Equal(document.Id, marker.SourceId);
        Assert.Equal("Document", marker.Kind);
        Assert.Equal(id, marker.SubmissionId);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(excluded.Baseline.Attachments).GetOriginalBytes());
        Assert.Empty(excluded.RetainedAttachments);
        Assert.Equal(addition.Id, Assert.Single(excluded.AddedAttachments).Id);
        attachmentVersion = await drafts.SetBaselineAttachmentRemovedAsync(part.Id, id, attachmentVersion, "Document", document.Id, false, ["admin"], default);
        var restored = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        Assert.Empty(restored.RemovedAttachments);
        Assert.Equal(document.Id, Assert.Single(restored.RetainedAttachments).SourceId);
        Assert.Empty(excluded.RetainedAttachments);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.SetBaselineAttachmentRemovedAsync(part.Id, id, attachmentVersion, "Document", document.Id, false, ["editor"], default));
        attachmentVersion = await drafts.SetBaselineAttachmentRemovedAsync(part.Id, id, attachmentVersion, "Document", document.Id, true, ["editor"], default);
        Assert.Equal(version, (await read.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == id)).RowVersion);
        Assert.Single(await read.PartSubmissionAudits.AsNoTracking().Where(item => item.PartId == part.Id).ToListAsync());
        Assert.Equal(new byte[] { 1, 2, 3 }, (await read.DocumentBlobs.AsNoTracking().SingleAsync(item => item.DocumentId == document.Id)).OriginalBytes);

        var reviewer = new ApprovalDecisionService(options, TimeProvider.System);
        var competingReviewer = new ApprovalDecisionService(noWaitOptions, TimeProvider.System);
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id,
            () => new PartContentTokenLookup(noWaitOptions, TimeProvider.System).GetAsync(part.Id, default));
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id,
            () => competingReviewer.DecideAsync(id, version, "applied", "Ok", actor, ["approver"], "Checked", default));
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id,
            () => competingReviewer.CorrectAsync(id, version, "applied", "Stop", actor, ["admin"], "Correction", default));
        Assert.False(await db.ApprovalDecisionAudits.AnyAsync(item => item.SubmissionId == id));
        await AssertPartEditBlockedByDecisionAsync(connection, noWaitOptions, part.Id, id, version, actor);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => reviewer.DecideAsync(id, version, "applied", "Stop", actor, ["approver"], null, default));
        await using var verify = new ApplicationDbContext(options);
        var updated = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.True(updated.Restore().IsPartLocked);
        Assert.False(updated.Restore().IsUsable);
        Assert.Equal(new PartUsability(id, false), await usability.GetAsync(part.Id, ["approver"], default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => drafts.SaveAsync(part.Id, id, attachmentVersion, draftDetails, ["editor"], default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => drafts.AddAttachmentAsync(part.Id, id, attachmentVersion,
            new StoredDraftAttachment(Guid.NewGuid(), "Document", "other.pdf", "", "application/pdf", [1], [2]), ["admin"], default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => drafts.RemoveAttachmentAsync(part.Id, id, attachmentVersion, addition.Id, ["admin"], default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => drafts.UpdateAttachmentMetadataAsync(part.Id, id, attachmentVersion, addition.Id, "locked.png", "", ["admin"], default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => drafts.ReplaceAttachmentContentAsync(part.Id, id, attachmentVersion, addition.Id, "Picture", "image/png", [1], [2], ["admin"], default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => drafts.SetBaselineAttachmentRemovedAsync(part.Id, id, attachmentVersion, "Document", document.Id, false, ["admin"], default));
        Assert.Equal("Revised draft", (await verify.PartDrafts.AsNoTracking().SingleAsync(item => item.PartId == part.Id)).Name);
        var lockedDraft = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["admin"], default));
        Assert.True(lockedDraft.IsCurrentSubmission);
        Assert.Equal("Revised draft", lockedDraft.Details.Name);
        Assert.Equal(addition.Id, Assert.Single(lockedDraft.AddedAttachments).Id);
        Assert.Empty(lockedDraft.RetainedAttachments);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => reviewer.DecideAsync(id, updated.RowVersion, "technical", "Ok", actor, ["editor"], null, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => submitter.SubmitAsync(part.Id, steps, actor, ["admin"], null, default));
        var audit = await verify.ApprovalDecisionAudits.SingleAsync(item => item.SubmissionId == id);
        Assert.Equal("Pending", audit.PreviousStatus);
        Assert.Equal("Ok", audit.NewStatus);
        Assert.Equal("Checked", audit.Reason);
        Assert.False(audit.IsCorrection);

        Assert.True(await reviewer.DecideAsync(id, updated.RowVersion, "technical", "Ok", actor, ["approver"], null, default));
        var afterTechnical = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.True(await reviewer.DecideAsync(id, afterTechnical.RowVersion, "environmental", "Ok", actor, ["approver"], null, default));
        var approved = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.Equal(new PartUsability(id, true), await usability.GetAsync(part.Id, ["reader"], default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => reviewer.CorrectAsync(id, approved.RowVersion, "applied", "Stop", actor, ["approver"], null, default));
        Assert.True(await reviewer.CorrectAsync(id, approved.RowVersion, "applied", "Stop", actor, ["admin"], "Correction", default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => reviewer.CorrectAsync(id, approved.RowVersion, "applied", "Ok", actor, ["admin"], null, default));
        var corrected = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.Equal(new[] { "Stop", "Ok", "Ok" }, corrected.Restore().Steps.Select(step => step.Status));
        Assert.True(corrected.Restore().IsPartLocked);
        Assert.False(corrected.Restore().IsUsable);
        Assert.Equal(new PartUsability(id, false), await usability.GetAsync(part.Id, ["admin"], default));
        var corrections = await verify.ApprovalDecisionAudits.AsNoTracking().Where(item => item.SubmissionId == id && item.IsCorrection).ToListAsync();
        var correction = Assert.Single(corrections);
        Assert.Equal("applied", correction.StepKey);
        Assert.Equal("Ok", correction.PreviousStatus);
        Assert.Equal("Stop", correction.NewStatus);
        Assert.Equal("test-user", correction.UserId);
        Assert.Equal("test", correction.IdentityProvider);
        Assert.Equal("SQL test reviewer", correction.UserDetails);
        Assert.Equal("Correction", correction.Reason);
        var auditEntries = (await auditLookup.GetAsync(part.Id, default))!;
        Assert.Equal(5, auditEntries.Count);
        Assert.Single(auditEntries, entry => entry.EventType == "Submission" && entry.SubmissionId == id && entry.UserDetails == actor.UserDetails);
        Assert.Equal(3, auditEntries.Count(entry => entry.EventType == "Decision"));
        var correctionEntry = Assert.Single(auditEntries, entry => entry.EventType == "Correction");
        Assert.Equal(id, correctionEntry.SubmissionId);
        Assert.Equal("applied", correctionEntry.StepKey);
        Assert.Equal("Ok", correctionEntry.PreviousStatus);
        Assert.Equal("Stop", correctionEntry.NewStatus);
        Assert.Equal("SQL test reviewer", correctionEntry.UserDetails);
        Assert.Equal("Correction", correctionEntry.Reason);
        Assert.All(auditEntries, entry => Assert.Equal(DateTimeKind.Utc, entry.OccurredAt.Kind));
        Assert.Equal(auditEntries.OrderByDescending(entry => entry.OccurredAt), auditEntries);
        var unrelatedPart = new ProductPart("Unrelated", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(unrelatedPart);
        await db.SaveChangesAsync();
        Assert.Empty((await auditLookup.GetAsync(unrelatedPart.Id, default))!);

        await using (var duplicate = new ApplicationDbContext(noWaitOptions))
        {
            duplicate.ApprovalSequences.Add(new StoredApprovalSequence(Guid.NewGuid(), part.Id, corrected.Restore()));
            var exception = await Assert.ThrowsAsync<DbUpdateException>(() => duplicate.SaveChangesAsync());
            Assert.Equal(2601, Assert.IsType<SqlException>(exception.InnerException).Number);
        }
        var rolledBackId = Guid.NewGuid();
        await SimulateSuccessorAsync(noWaitOptions, part.Id, id, rolledBackId, actor, commit: false);
        Assert.True((await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == id)).IsCurrent);
        Assert.False(await verify.ApprovalSequences.AnyAsync(item => item.Id == rolledBackId));

        var successorId = Guid.NewGuid();
        await SimulateSuccessorAsync(noWaitOptions, part.Id, id, successorId, actor, commit: true);
        var historical = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == id);
        var successor = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == successorId);
        Assert.False(historical.IsCurrent);
        await Assert.ThrowsAsync<InvalidOperationException>(() => submitter.SubmitAsync(part.Id, steps, actor, ["editor"], null, default, id));
        Assert.Equal(new[] { "Stop", "Ok", "Ok" }, historical.Restore().Steps.Select(step => step.Status));
        var historicalAudit = (await auditLookup.GetAsync(part.Id, default))!;
        Assert.Contains(historicalAudit, entry => entry.EventType == "Correction" && entry.SubmissionId == id);
        Assert.Contains(historicalAudit, entry => entry.EventType == "Submission" && entry.SubmissionId == successorId);
        Assert.True(successor.IsCurrent);
        Assert.True(successor.Restore().IsPartLocked);
        Assert.False(successor.Restore().IsUsable);
        Assert.All(successor.Restore().Steps, step => Assert.Equal("Pending", step.Status));
        Assert.Equal(new PartUsability(successorId, false), await usability.GetAsync(part.Id, ["reader"], default));
        var historicalDraft = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        Assert.False(historicalDraft.IsCurrentSubmission);
        Assert.Equal(id, historicalDraft.SubmissionId);
        Assert.Equal("Revised draft", historicalDraft.Details.Name);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(historicalDraft.Baseline.Attachments).GetOriginalBytes());
        Assert.Equal(new byte[] { 10, 11 }, Assert.Single(historicalDraft.AddedAttachments).GetOriginalBytes());
        Assert.Equal("edited.png", Assert.Single(historicalDraft.AddedAttachments).Name);
        Assert.Equal(document.Id, Assert.Single(historicalDraft.RemovedAttachments).SourceId);
        Assert.Empty(historicalDraft.RetainedAttachments);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.ReplaceAttachmentContentAsync(part.Id, id, attachmentVersion, addition.Id, "Picture", "image/png", [1], [2], ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.AddAttachmentAsync(part.Id, id, attachmentVersion, addition, ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.UpdateAttachmentMetadataAsync(part.Id, id, attachmentVersion, addition.Id, "old.png", "", ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.RemoveAttachmentAsync(part.Id, id, attachmentVersion, addition.Id, ["editor"], default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => drafts.SetBaselineAttachmentRemovedAsync(part.Id, id, attachmentVersion, "Document", document.Id, false, ["editor"], default));
        Assert.Equal("SQL test part", (await verify.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == id)).Name);
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => reviewer.DecideAsync(id, historical.RowVersion, "applied", "Ok", actor, ["admin"], null, default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => reviewer.CorrectAsync(id, historical.RowVersion, "applied", "Ok", actor, ["admin"], null, default));

        foreach (var stepKey in new[] { "applied", "technical", "environmental" })
        {
            Assert.True(await reviewer.DecideAsync(successorId, successor.RowVersion, stepKey, "Ok", actor, ["approver"], null, default));
            successor = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == successorId);
        }
        Assert.True(successor.Restore().IsUsable);
        var changer = new LockedPartChangeService(options, TimeProvider.System);
        var details = new ProductPartDetails("Changed by admin", "Initial", "Maker", "Model", part.ApplicationDate);
        var competingChanger = new LockedPartChangeService(noWaitOptions, TimeProvider.System);
        await AssertBlockedByPartEditAsync(noWaitOptions, part.Id,
            () => competingChanger.ChangeAsync(part.Id, successorId, successor.RowVersion, details, actor, ["admin"], null, default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => changer.ChangeAsync(part.Id, successorId, successor.RowVersion, details, actor, ["editor"], null, default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => changer.ChangeAsync(part.Id, id, historical.RowVersion, details, actor, ["admin"], null, default));
        var unchanged = new ProductPartDetails("SQL test part", "Initial", "Maker", "Model", part.ApplicationDate);
        Assert.Null(await changer.ChangeAsync(part.Id, successorId, successor.RowVersion, unchanged, actor, ["admin"], null, default));
        var failingOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection).AddInterceptors(new FailPartChangeSaveInterceptor()).Options;
        await Assert.ThrowsAsync<InvalidOperationException>(() => new LockedPartChangeService(failingOptions, TimeProvider.System)
            .ChangeAsync(part.Id, successorId, successor.RowVersion, details, actor, ["admin"], "Fault", default));
        Assert.True((await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == successorId)).IsCurrent);
        Assert.Equal("SQL test part", (await verify.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        Assert.Equal(2, await verify.ApprovalSequences.CountAsync(item => item.PartId == part.Id));

        await verify.ProductParts.Where(item => item.Id == part.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "Drift"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => changer.ChangeAsync(part.Id, successorId, successor.RowVersion, details, actor, ["admin"], null, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => reviewer.DecideAsync(successorId, successor.RowVersion, "applied", "Ok", actor, ["approver"], null, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => usability.GetAsync(part.Id, ["reader"], default));
        Assert.True(await reviewer.CorrectAsync(successorId, successor.RowVersion, "environmental", "Stop", actor, ["admin"], "Override", default));
        successor = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == successorId);
        Assert.True(await reviewer.CorrectAsync(successorId, successor.RowVersion, "environmental", "Ok", actor, ["admin"], "Override", default));
        successor = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == successorId);
        Assert.True(successor.Restore().IsUsable);
        await Assert.ThrowsAsync<InvalidOperationException>(() => usability.GetAsync(part.Id, ["reader"], default));
        var driftCorrections = await verify.ApprovalDecisionAudits.AsNoTracking()
            .Where(item => item.SubmissionId == successorId && item.IsCorrection).ToListAsync();
        Assert.Equal(2, driftCorrections.Count);
        Assert.Contains(driftCorrections, item => item.StepKey == "environmental" && item.PreviousStatus == "Stop" && item.NewStatus == "Ok" && item.Reason == "Override");
        await verify.ProductParts.Where(item => item.Id == part.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "SQL test part"));
        await verify.Documents.Where(item => item.Id == document.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "changed.pdf"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => reviewer.DecideAsync(successorId, successor.RowVersion, "applied", "Ok", actor, ["approver"], null, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => changer.ChangeAsync(part.Id, successorId, successor.RowVersion, details, actor, ["admin"], null, default));
        await verify.Documents.Where(item => item.Id == document.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.Name, "sheet.pdf"));
        await verify.DocumentBlobs.Where(item => item.DocumentId == document.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.OriginalBytes, new byte[] { 9, 2, 3 }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => reviewer.DecideAsync(successorId, successor.RowVersion, "applied", "Ok", actor, ["approver"], null, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => changer.ChangeAsync(part.Id, successorId, successor.RowVersion, details, actor, ["admin"], null, default));
        await Assert.ThrowsAsync<InvalidOperationException>(() => usability.GetAsync(part.Id, ["reader"], default));
        var retainedDraft = Assert.IsType<PartDraftView>(await drafts.GetAsync(part.Id, ["editor"], default));
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(retainedDraft.Baseline.Attachments).GetOriginalBytes());
        await verify.DocumentBlobs.Where(item => item.DocumentId == document.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.OriginalBytes, new byte[] { 1, 2, 3 }));
        var changedId = await changer.ChangeAsync(part.Id, successorId, successor.RowVersion, details, actor, ["admin"], "Approved change", default);
        Assert.NotNull(changedId);
        var changed = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == changedId);
        Assert.True(changed.IsCurrent);
        Assert.True(changed.Restore().IsPartLocked);
        Assert.All(changed.Restore().Steps, step => Assert.Equal("Pending", step.Status));
        Assert.Equal(new PartUsability(changedId, false), await usability.GetAsync(part.Id, ["reader"], default));
        var changedSnapshot = await verify.PartSubmissionSnapshots.AsNoTracking().Include(item => item.Attachments).SingleAsync(item => item.Id == changedId);
        Assert.Equal("Changed by admin", changedSnapshot.Name);
        Assert.Equal(new byte[] { 1, 2, 3 }, Assert.Single(changedSnapshot.Attachments).GetOriginalBytes());
        var changeAudit = await verify.PartSubmissionAudits.AsNoTracking().SingleAsync(item => item.SubmissionId == changedId);
        Assert.Equal(successorId, changeAudit.PreviousSubmissionId);
        Assert.Equal("test-user", changeAudit.UserId);
        Assert.Equal("Approved change", changeAudit.Reason);
        var oldSuccessor = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == successorId);
        Assert.False(oldSuccessor.IsCurrent);
        Assert.All(oldSuccessor.Restore().Steps, step => Assert.Equal("Ok", step.Status));
        Assert.Equal("SQL test part", (await verify.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == successorId)).Name);
        Assert.Equal("Changed by admin", (await verify.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);

        await verify.PartDraftAttachmentRemovals.Where(item => item.PartId == part.Id).ExecuteDeleteAsync();
        await verify.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM [PartSubmissionSnapshotAttachments] WHERE [SnapshotId] = {id}");
        await verify.PartSubmissionSnapshots.Where(item => item.Id == id).ExecuteDeleteAsync();
        var missingBaseline = await Assert.ThrowsAsync<InvalidOperationException>(() => drafts.GetAsync(part.Id, ["editor"], default));
        Assert.Contains("snapshot is missing", missingBaseline.Message);
        Assert.Equal("Revised draft", (await verify.PartDrafts.AsNoTracking().SingleAsync(item => item.PartId == part.Id)).Name);
        await verify.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM [PartSubmissionSnapshotAttachments] WHERE [SnapshotId] = {changedId}");
        await verify.PartSubmissionSnapshots.Where(item => item.Id == changedId).ExecuteDeleteAsync();
        var missingCurrentSnapshot = await Assert.ThrowsAsync<InvalidOperationException>(() => usability.GetAsync(part.Id, ["reader"], default));
        Assert.Contains("snapshot is missing", missingCurrentSnapshot.Message);
        await verify.ApprovalSequences.Where(item => item.Id == changedId).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.IsCurrent, false));
        var missingCurrent = await Assert.ThrowsAsync<InvalidOperationException>(() => usability.GetAsync(part.Id, ["reader"], default));
        Assert.Contains("no current submission", missingCurrent.Message);
    }

    private static async Task SimulateSuccessorAsync(DbContextOptions<ApplicationDbContext> options, int partId, Guid previousId,
        Guid successorId, ApprovalActor actor, bool commit)
    {
        await using var db = new ApplicationDbContext(options);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var part = await db.ProductParts.FromSqlInterpolated($"SELECT * FROM [ProductParts] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {partId}").SingleAsync();
        var previous = await db.ApprovalSequences.SingleAsync(item => item.Id == previousId);
        var successor = previous.CreateSuccessorForLockedChange(successorId, ["admin"]);
        await db.SaveChangesAsync();
        var documents = await db.Documents.Include(item => item.Blob).Where(item => item.PartId == partId).ToListAsync();
        var pictures = await db.Pictures.Include(item => item.Blob).Where(item => item.PartId == partId).ToListAsync();
        db.ApprovalSequences.Add(successor);
        db.PartSubmissionSnapshots.Add(new StoredPartSnapshot(successorId, part, documents, pictures, DateTime.UtcNow));
        db.PartSubmissionAudits.Add(new PartSubmissionAudit(successorId, partId, actor, DateTime.UtcNow, "Test version"));
        await db.SaveChangesAsync();
        if (commit)
        {
            await transaction.CommitAsync();
        }
        else
        {
            await transaction.RollbackAsync();
        }
    }

    private static async Task AssertBlockedByPartEditAsync(DbContextOptions<ApplicationDbContext> options, int partId, Func<Task> operation)
    {
        await using var writer = new ApplicationDbContext(options);
        await using var transaction = await writer.Database.BeginTransactionAsync();
        var part = await writer.ProductParts.SingleAsync(item => item.Id == partId);
        part.Update("Uncommitted edit", part.Description, part.Manufacturer, part.Designation, part.ApplicationDate);
        await writer.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(operation);
        var sqlException = Assert.IsType<SqlException>(exception.InnerException);
        Assert.Equal(1222, sqlException.Number);
        await transaction.RollbackAsync();
    }

    private static async Task AssertPartEditBlockedByDecisionAsync(string connection, DbContextOptions<ApplicationDbContext> writerOptions,
        int partId, Guid submissionId, byte[] version, ApprovalActor actor)
    {
        await using var writer = new ApplicationDbContext(writerOptions);
        await writer.Database.OpenConnectionAsync();
        await writer.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 0");
        var part = await writer.ProductParts.SingleAsync(item => item.Id == partId);
        var gate = new HoldPartLockInterceptor();
        var reviewerOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection).AddInterceptors(gate).Options;
        var reviewer = new ApprovalDecisionService(reviewerOptions, TimeProvider.System);
        var decision = reviewer.DecideAsync(submissionId, version, "applied", "Ok", actor, ["approver"], "Checked", default);
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(10));
            part.Update("Blocked edit", part.Description, part.Manufacturer, part.Designation, part.ApplicationDate);
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => writer.SaveChangesAsync());
            var updateException = Assert.IsType<DbUpdateException>(exception.InnerException);
            Assert.Equal(1222, Assert.IsType<SqlException>(updateException.InnerException).Number);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        Assert.True(await decision);
        await using var verify = new ApplicationDbContext(writerOptions);
        Assert.Equal("SQL test part", (await verify.ProductParts.AsNoTracking().SingleAsync(item => item.Id == partId)).Name);
    }

    private sealed class FailAfterMarkerSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<StoredDraftAttachmentRemoval>().Any())
                throw new InvalidOperationException("Injected failure after saving a draft exclusion and before commit.");
            return base.SavedChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class FailAfterDraftAttachmentSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<StoredDraftAttachment>().Any())
                throw new InvalidOperationException("Injected failure after saving a draft attachment and before commit.");
            return base.SavedChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class FailDraftRemovalSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<StoredPartDraft>().Any(entry => entry.State == EntityState.Modified))
                throw new InvalidOperationException("Injected failure after removing a draft attachment and before updating the draft.");
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class FailPartChangeSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<PartSubmissionAudit>()
                .Any(entry => entry.State == EntityState.Added && entry.Entity.PreviousSubmissionId.HasValue))
            {
                throw new InvalidOperationException("Injected failure before saving the new snapshot and audit.");
            }
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class HoldPartLockInterceptor : DbCommandInterceptor
    {
        internal TaskCompletionSource Acquired { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDLOCK", StringComparison.Ordinal))
            {
                Acquired.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }
            return result;
        }
    }

    private sealed class NoWaitPartLockInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDLOCK", StringComparison.Ordinal))
            {
                command.CommandText = "SET LOCK_TIMEOUT 0; " + command.CommandText;
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
