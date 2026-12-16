using System.Data;
using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class LegacyAttachmentOwnerRaceTests
{
    [SqlApprovalWorkflowFact]
    public async Task Mutations_StaleOwnerForSubmittedPart_RejectUpdatesAndDeletes()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Submitted owner", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var document = new Document("safe.pdf", DateTime.UtcNow, "", part.Id);
        var picture = new Picture("safe.png", DateTime.UtcNow, "", part.Id);
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        picture.SetBlob(new PictureBlob([3], [4], "image/png"));
        db.Documents.Add(document);
        db.Pictures.Add(picture);
        await db.SaveChangesAsync();
        await SubmitAsync(options, part.Id);
        var service = new LegacyAttachmentProtectionService(options, new LegacyAttachmentProtection("true"));

        Assert.Equal(LegacyAttachmentResult.OwnerChanged, await service.UpdateDocumentAsync(document.Id, "bad", "", null, null, null, default));
        Assert.Equal(LegacyAttachmentResult.OwnerChanged, await service.DeleteDocumentAsync(document.Id, null, default));
        Assert.Equal(LegacyAttachmentResult.OwnerChanged, await service.UpdatePictureAsync(picture.Id, "bad", "", null, null, null, default));
        Assert.Equal(LegacyAttachmentResult.OwnerChanged, await service.DeletePictureAsync(picture.Id, null, default));
        var savedDocument = await db.Documents.AsNoTracking().SingleAsync(item => item.Id == document.Id);
        var savedPicture = await db.Pictures.AsNoTracking().SingleAsync(item => item.Id == picture.Id);
        Assert.Equal("safe.pdf", savedDocument.Name);
        Assert.Equal(part.Id, savedDocument.PartId);
        Assert.Equal("safe.png", savedPicture.Name);
        Assert.Equal(part.Id, savedPicture.PartId);
    }

    [SqlApprovalWorkflowFact]
    public async Task DeleteDocument_OwnerChangesWhileWaitingForPartLock_RejectsDelete()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var previous = new ProductPart("Previous owner", "", "", "", DateTime.UtcNow);
        var current = new ProductPart("Current owner", "", "", "", DateTime.UtcNow);
        db.ProductParts.AddRange(previous, current);
        await db.SaveChangesAsync();
        var document = new Document("race.pdf", DateTime.UtcNow, "", previous.Id);
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        db.Documents.Add(document);
        await db.SaveChangesAsync();
        var observer = new LockAttemptInterceptor();
        var observedOptions = CreateOptions(observer);
        var service = new LegacyAttachmentProtectionService(observedOptions, new LegacyAttachmentProtection("true"));
        await using var holder = new ApplicationDbContext(options);
        await using var transaction = await holder.Database.BeginTransactionAsync(IsolationLevel.Serializable);
        await holder.ProductParts.FromSqlInterpolated($"SELECT * FROM [ProductParts] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {previous.Id}").AsNoTracking().ToListAsync();
        var pending = service.DeleteDocumentAsync(document.Id, previous.Id, default);
        try
        {
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(pending.IsCompleted);
            await db.Documents.Where(item => item.Id == document.Id).ExecuteUpdateAsync(setters => setters.SetProperty(item => item.PartId, current.Id));
            await SubmitAsync(options, current.Id);
        }
        finally
        {
            await transaction.RollbackAsync();
        }
        Assert.Equal(LegacyAttachmentResult.OwnerChanged, await pending);
        var saved = await db.Documents.AsNoTracking().SingleAsync(item => item.Id == document.Id);
        Assert.Equal(current.Id, saved.PartId);
        Assert.Equal("race.pdf", saved.Name);
    }

    [SqlApprovalWorkflowFact]
    public async Task Mutations_StaleNonNullOwner_RejectAndPreserveDisabledBehavior()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var previous = new ProductPart("Previous", "", "", "", DateTime.UtcNow);
        var current = new ProductPart("Current", "", "", "", DateTime.UtcNow);
        db.ProductParts.AddRange(previous, current);
        var document = new Document("standalone.pdf", DateTime.UtcNow, "", null);
        var picture = new Picture("standalone.png", DateTime.UtcNow, "", null);
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        picture.SetBlob(new PictureBlob([3], [4], "image/png"));
        db.Documents.Add(document);
        db.Pictures.Add(picture);
        await db.SaveChangesAsync();
        var guarded = new LegacyAttachmentProtectionService(options, new LegacyAttachmentProtection("true"));

        Assert.Equal(LegacyAttachmentResult.OwnerChanged, await guarded.UpdateDocumentAsync(document.Id, "bad", "", previous.Id, null, null, default));
        Assert.Equal(LegacyAttachmentResult.OwnerChanged, await guarded.DeleteDocumentAsync(document.Id, previous.Id, default));
        Assert.Equal(LegacyAttachmentResult.OwnerChanged, await guarded.UpdatePictureAsync(picture.Id, "bad", "", previous.Id, null, null, default));
        Assert.Equal(LegacyAttachmentResult.OwnerChanged, await guarded.DeletePictureAsync(picture.Id, previous.Id, default));
        Assert.Equal(LegacyAttachmentResult.Completed, await guarded.UpdatePictureAsync(picture.Id, "edited.png", "", null, current.Id, null, default));
        Assert.Equal(LegacyAttachmentResult.OwnerChanged, await guarded.DeletePictureAsync(picture.Id, previous.Id, default));
        Assert.Equal(LegacyAttachmentResult.Completed, await guarded.DeletePictureAsync(picture.Id, current.Id, default));
        var disabled = new LegacyAttachmentProtectionService(options, new LegacyAttachmentProtection("false"));
        Assert.Equal(LegacyAttachmentResult.Completed, await disabled.UpdateDocumentAsync(document.Id, "edited.pdf", "", previous.Id, current.Id, null, default));
        var saved = await db.Documents.AsNoTracking().SingleAsync(item => item.Id == document.Id);
        Assert.Equal("edited.pdf", saved.Name);
        Assert.Equal(current.Id, saved.PartId);
        Assert.False(await db.Pictures.AnyAsync(item => item.Id == picture.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task Mutations_MissingCurrentOrTargetPart_ReturnNotFoundWithoutChangingAttachment()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Deleted", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        var document = new Document("safe.pdf", DateTime.UtcNow, "", null);
        var picture = new Picture("safe.png", DateTime.UtcNow, "", null);
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        picture.SetBlob(new PictureBlob([3], [4], "image/png"));
        db.Documents.Add(document);
        db.Pictures.Add(picture);
        await db.SaveChangesAsync();
        await db.ProductParts.Where(item => item.Id == part.Id).ExecuteDeleteAsync();
        var service = new LegacyAttachmentProtectionService(options, new LegacyAttachmentProtection("true"));

        Assert.Equal(LegacyAttachmentResult.NotFound, await service.UpdateDocumentAsync(document.Id, "bad", "", null, part.Id, null, default));
        Assert.Equal(LegacyAttachmentResult.NotFound, await service.UpdatePictureAsync(picture.Id, "bad", "", null, part.Id, null, default));
        Assert.Equal(LegacyAttachmentResult.NotFound, await service.DeleteDocumentAsync(document.Id, part.Id, default));
        Assert.Equal(LegacyAttachmentResult.NotFound, await service.DeletePictureAsync(picture.Id, part.Id, default));
        Assert.Equal("safe.pdf", (await db.Documents.AsNoTracking().SingleAsync(item => item.Id == document.Id)).Name);
        Assert.Equal("safe.png", (await db.Pictures.AsNoTracking().SingleAsync(item => item.Id == picture.Id)).Name);
    }

    [SqlApprovalWorkflowFact]
    public async Task SubmitAsync_GuardedUploadCommitsAfterToken_RejectsStaleContent()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Upload first", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var token = (await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default))!;
        var document = new Document("sheet.pdf", DateTime.UtcNow, "", part.Id);
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        var protection = new LegacyAttachmentProtection("true");
        var gate = new AcquiredLockInterceptor();
        var attachments = new LegacyAttachmentProtectionService(CreateOptions(gate), protection);
        var submissionObserver = new LockAttemptInterceptor();
        var service = new PartSubmissionService(CreateOptions(submissionObserver), TimeProvider.System, protection);
        var upload = attachments.CreateDocumentAsync(document, default);
        Task<Guid>? submission = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            submission = service.SubmitAsync(part.Id,
                [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)],
                new ApprovalActor("tester", "test", "Tester"), ["editor"], null, default, Guid.NewGuid(), token);
            await submissionObserver.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(submission.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        Assert.Equal(LegacyAttachmentResult.Completed, await upload);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => submission!);
        Assert.Contains("saved part or attachments changed", error.Message);
        Assert.False(await db.ApprovalSequences.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
        Assert.True(await db.Documents.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task CreateDocumentAsync_SubmissionHoldsPartLock_RejectsLateUpload()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Submit first", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var token = (await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default))!;
        var gate = new AcquiredLockInterceptor();
        var protection = new LegacyAttachmentProtection("true");
        var service = new PartSubmissionService(CreateOptions(gate), TimeProvider.System, protection);
        var uploadObserver = new LockAttemptInterceptor();
        var attachments = new LegacyAttachmentProtectionService(CreateOptions(uploadObserver), protection);
        var document = new Document("late.pdf", DateTime.UtcNow, "", part.Id);
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        var submission = service.SubmitAsync(part.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)],
            new ApprovalActor("tester", "test", "Tester"), ["editor"], null, default, Guid.NewGuid(), token);
        Task<LegacyAttachmentResult>? upload = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            upload = attachments.CreateDocumentAsync(document, default);
            await uploadObserver.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(upload.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }

        var submissionId = await submission;
        Assert.Equal(LegacyAttachmentResult.Submitted, await upload!);
        Assert.False(await db.Documents.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
        var snapshot = await db.PartSubmissionSnapshots.AsNoTracking().Include(item => item.Attachments)
            .SingleAsync(item => item.Id == submissionId);
        Assert.Empty(snapshot.Attachments);
    }

    private static DbContextOptions<ApplicationDbContext> CreateOptions(DbCommandInterceptor? interceptor = null)
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection);
        if (interceptor is not null)
            builder.AddInterceptors(interceptor);
        return builder.Options;
    }

    private static Task<Guid> SubmitAsync(DbContextOptions<ApplicationDbContext> options, int partId) =>
        new PartSubmissionService(options, TimeProvider.System).SubmitAsync(partId,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)],
            new ApprovalActor("tester", "test", "Tester"), ["editor"], null, default);

    private sealed class AcquiredLockInterceptor : DbCommandInterceptor
    {
        internal TaskCompletionSource Acquired { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDLOCK", StringComparison.Ordinal))
            {
                Acquired.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }
            return result;
        }
    }

    private sealed class LockAttemptInterceptor : DbCommandInterceptor
    {
        internal TaskCompletionSource Attempting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDLOCK", StringComparison.Ordinal))
                Attempting.TrySetResult();
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
