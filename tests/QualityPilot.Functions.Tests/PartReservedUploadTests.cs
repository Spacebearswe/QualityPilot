using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class PartReservedUploadTests
{
    private static readonly ApprovalActor Actor = new("upload-user", "test", "User");
    private static readonly ApprovalStepDefinition[] Steps = [new("applied", "Applied", ["approver"], true)];

    [SqlApprovalWorkflowFact]
    public async Task CompleteDocumentAsync_ConcurrentIdenticalRetries_ReturnOneRetainedAttachment()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Reserved upload", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var reservationId = Guid.NewGuid();
        var reservations = new PartUploadReservationService(options);
        await reservations.ReserveAsync(part.Id, reservationId, "Document", Actor, ["editor"], default);
        var service = new PartReservedUploadService(options);
        var results = await Task.WhenAll(
            service.CompleteDocumentAsync(part.Id, reservationId, Document(part.Id), Actor, ["editor"], default),
            service.CompleteDocumentAsync(part.Id, reservationId, Document(part.Id), Actor, ["editor"], default));
        Assert.Equal(results[0], results[1]);
        var stored = await db.PartUploadReservations.AsNoTracking().SingleAsync(item => item.Id == reservationId);
        Assert.Equal(results[0], stored.AttachmentId);
        Assert.StartsWith("v1:", stored.ContentFingerprint);
        var view = await new PartUploadReservationLookup(options).GetAsync(part.Id, reservationId, Actor, ["editor"], default);
        Assert.Equal(new PartUploadReservationView(part.Id, reservationId, "Document", "Completed", results[0]), view);
        var document = Assert.Single(await db.Documents.AsNoTracking().Include(item => item.Blob).Where(item => item.PartId == part.Id).ToListAsync());
        Assert.Equal(results[0], document.Id);
        Assert.Equal(new byte[] { 1, 2 }, document.Blob!.OriginalBytes);
        await Assert.ThrowsAsync<UploadReservationConflictException>(() => service.CompleteDocumentAsync(part.Id, reservationId, Document(part.Id, [9]), Actor, ["editor"], default));
        await Assert.ThrowsAsync<UploadReservationConflictException>(() => service.CompletePictureAsync(part.Id, reservationId, Picture(part.Id), Actor, ["editor"], default));
        await Assert.ThrowsAsync<UploadReservationConflictException>(() => service.CompleteDocumentAsync(part.Id, reservationId, Document(part.Id), new ApprovalActor("other", "test", "Other"), ["editor"], default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CompleteDocumentAsync(part.Id, reservationId, Document(part.Id), Actor, ["reader"], default));
        await Assert.ThrowsAsync<UploadReservationConflictException>(() => reservations.CancelAsync(part.Id, reservationId, "Document", Actor, ["editor"], default));
        await Assert.ThrowsAsync<UploadReservationConflictException>(() => reservations.ReserveAsync(part.Id, reservationId, "Document", Actor, ["editor"], default));
        var token = (await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default))!;
        var submissions = new PartSubmissionService(options, TimeProvider.System, new LegacyAttachmentProtection("true"));
        var submitted = await submissions.SubmitAsync(part.Id, Steps, Actor, ["editor"], null, default, Guid.NewGuid(), token);
        var snapshot = await db.PartSubmissionSnapshots.AsNoTracking().Include(item => item.Attachments).SingleAsync(item => item.Id == submitted);
        Assert.Equal(results[0], Assert.Single(snapshot.Attachments).SourceId);
        Assert.Equal(results[0], await service.CompleteDocumentAsync(part.Id, reservationId, Document(part.Id), Actor, ["editor"], default));
    }

    [SqlApprovalWorkflowFact]
    public async Task CompletePictureAsync_FailureBeforeCompletion_RollsBackAttachmentAndAllowsRetry()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Rollback", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var id = Guid.NewGuid();
        var reservations = new PartUploadReservationService(options);
        await reservations.ReserveAsync(part.Id, id, "Picture", Actor, ["editor"], default);
        var failing = new PartReservedUploadService(CreateOptions(new FailCompletionInterceptor()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failing.CompletePictureAsync(part.Id, id, Picture(part.Id), Actor, ["editor"], default));
        Assert.False(await db.Pictures.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
        var pending = await db.PartUploadReservations.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.Null(pending.AttachmentId);
        Assert.Null(pending.ContentFingerprint);
        var failingAfterSave = new PartReservedUploadService(CreateOptions(new FailAfterCompletionInterceptor()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failingAfterSave.CompletePictureAsync(part.Id, id, Picture(part.Id), Actor, ["editor"], default));
        Assert.False(await db.Pictures.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
        var afterSave = await db.PartUploadReservations.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.Null(afterSave.AttachmentId);
        Assert.Null(afterSave.ContentFingerprint);
        var service = new PartReservedUploadService(options);
        var pictureId = await service.CompletePictureAsync(part.Id, id, Picture(part.Id), Actor, ["editor"], default);
        var picture = await db.Pictures.AsNoTracking().Include(item => item.Blob).SingleAsync(item => item.Id == pictureId);
        Assert.Equal(new byte[] { 3, 4 }, picture.Blob!.OriginalBytes);
        Assert.Equal(pictureId, await service.CompletePictureAsync(part.Id, id, Picture(part.Id), Actor, ["editor"], default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.CompletePictureAsync(part.Id, Guid.NewGuid(), Picture(part.Id), Actor, ["editor"], default));
    }

    [SqlApprovalWorkflowFact]
    public async Task CompleteDocumentAsync_CancellationWinsPartLock_RejectsLateUpload()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Cancel first", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var id = Guid.NewGuid();
        await new PartUploadReservationService(options).ReserveAsync(part.Id, id, "Document", Actor, ["editor"], default);
        var gate = new AcquiredLockInterceptor();
        var cancellation = new PartUploadReservationService(CreateOptions(gate)).CancelAsync(part.Id, id, "Document", Actor, ["editor"], default);
        var observer = new LockAttemptInterceptor();
        Task<int>? completion = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            completion = new PartReservedUploadService(CreateOptions(observer)).CompleteDocumentAsync(part.Id, id, Document(part.Id), Actor, ["editor"], default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(completion.IsCompleted);
        }
        finally { gate.Release.TrySetResult(); }
        Assert.True(await cancellation);
        var error = await Assert.ThrowsAsync<UploadReservationConflictException>(() => completion!);
        Assert.Contains("cancelled", error.Message);
        Assert.False(await db.Documents.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task CancelAsync_CompletionWinsPartLock_RejectsCancellation()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Complete first", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var id = Guid.NewGuid();
        await new PartUploadReservationService(options).ReserveAsync(part.Id, id, "Picture", Actor, ["editor"], default);
        var gate = new AcquiredLockInterceptor();
        var completion = new PartReservedUploadService(CreateOptions(gate)).CompletePictureAsync(part.Id, id, Picture(part.Id), Actor, ["editor"], default);
        var observer = new LockAttemptInterceptor();
        Task<bool>? cancellation = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            cancellation = new PartUploadReservationService(CreateOptions(observer)).CancelAsync(part.Id, id, "Picture", Actor, ["editor"], default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(cancellation.IsCompleted);
        }
        finally { gate.Release.TrySetResult(); }
        var pictureId = await completion;
        await Assert.ThrowsAsync<UploadReservationConflictException>(() => cancellation!);
        var stored = await db.PartUploadReservations.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.False(stored.IsCancelled);
        Assert.Equal(pictureId, stored.AttachmentId);
    }

    [SqlApprovalWorkflowFact]
    public async Task SubmitAsync_CompletionWinsPartLock_RejectsStaleToken()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Completion before submission", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var token = (await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default))!;
        var id = Guid.NewGuid();
        await new PartUploadReservationService(options).ReserveAsync(part.Id, id, "Document", Actor, ["editor"], default);
        var gate = new AcquiredLockInterceptor();
        var completion = new PartReservedUploadService(CreateOptions(gate)).CompleteDocumentAsync(part.Id, id, Document(part.Id), Actor, ["editor"], default);
        var observer = new LockAttemptInterceptor();
        Task<Guid>? submission = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            submission = new PartSubmissionService(CreateOptions(observer), TimeProvider.System, new LegacyAttachmentProtection("true"))
                .SubmitAsync(part.Id, Steps, Actor, ["editor"], null, default, Guid.NewGuid(), token);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(submission.IsCompleted);
        }
        finally { gate.Release.TrySetResult(); }
        var documentId = await completion;
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => submission!);
        Assert.Contains("saved part or attachments changed", error.Message);
        Assert.True(await db.Documents.AsNoTracking().AnyAsync(item => item.Id == documentId));
        Assert.False(await db.ApprovalSequences.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
    }

    private static Document Document(int partId, byte[]? bytes = null)
    {
        var document = new Document("sheet.pdf", DateTime.UtcNow, "notes", partId);
        document.SetBlob(new DocumentBlob(bytes ?? [1, 2], [5], "application/pdf"));
        return document;
    }

    private static Picture Picture(int partId)
    {
        var picture = new Picture("image.png", DateTime.UtcNow, "notes", partId);
        picture.SetBlob(new PictureBlob([3, 4], [6], "image/png"));
        return picture;
    }

    private static DbContextOptions<ApplicationDbContext> CreateOptions(IInterceptor? interceptor = null)
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection);
        if (interceptor is not null) builder.AddInterceptors(interceptor);
        return builder.Options;
    }

    private sealed class FailCompletionInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<StoredPartUploadReservation>().Any(entry => entry.State == EntityState.Modified && entry.Entity.AttachmentId is not null))
                throw new InvalidOperationException("Injected failure after attachment insert and before completion.");
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }

    private sealed class FailAfterCompletionInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<StoredPartUploadReservation>().Any(entry => entry.Entity.AttachmentId is not null))
                throw new InvalidOperationException("Injected failure after completion save and before commit.");
            return base.SavedChangesAsync(eventData, result, cancellationToken);
        }
    }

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
            if (command.CommandText.Contains("UPDLOCK", StringComparison.Ordinal)) Attempting.TrySetResult();
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
