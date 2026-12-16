using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class PendingUploadAttachmentTests
{
    [SqlApprovalWorkflowFact]
    public async Task Mutations_PendingReservation_BlocksBothKindsAndBothOwnersUntilCancelled()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Pending", "", "", "", DateTime.UtcNow);
        var other = new ProductPart("Other", "", "", "", DateTime.UtcNow);
        db.ProductParts.AddRange(part, other);
        await db.SaveChangesAsync();
        var document = Document(part.Id);
        var picture = Picture(part.Id);
        var otherDocument = Document(other.Id);
        var otherPicture = Picture(other.Id);
        db.Documents.AddRange(document, otherDocument);
        db.Pictures.AddRange(picture, otherPicture);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("owner", "test", "Owner");
        var id = Guid.NewGuid();
        var reservations = new PartUploadReservationService(options);
        await reservations.ReserveAsync(part.Id, id, "Document", actor, ["editor"], default);
        var service = Guard(options, false, true);
        Assert.Equal(LegacyAttachmentResult.PendingUpload, await service.CreateDocumentAsync(Document(part.Id), default));
        Assert.Equal(LegacyAttachmentResult.PendingUpload, await service.CreatePictureAsync(Picture(part.Id), default));
        Assert.Equal(LegacyAttachmentResult.PendingUpload, await service.UpdateDocumentAsync(document.Id, "changed.pdf", "", part.Id, other.Id, null, default));
        Assert.Equal(LegacyAttachmentResult.PendingUpload, await service.UpdatePictureAsync(picture.Id, "changed.png", "", part.Id, other.Id, null, default));
        Assert.Equal(LegacyAttachmentResult.PendingUpload, await service.UpdateDocumentAsync(otherDocument.Id, "changed.pdf", "", other.Id, part.Id, null, default));
        Assert.Equal(LegacyAttachmentResult.PendingUpload, await service.UpdatePictureAsync(otherPicture.Id, "changed.png", "", other.Id, part.Id, null, default));
        Assert.Equal(LegacyAttachmentResult.PendingUpload, await service.DeleteDocumentAsync(document.Id, part.Id, default));
        Assert.Equal(LegacyAttachmentResult.PendingUpload, await service.DeletePictureAsync(picture.Id, part.Id, default));
        Assert.Equal(LegacyAttachmentResult.OwnerChanged, await service.DeleteDocumentAsync(document.Id, null, default));
        Assert.Equal(LegacyAttachmentResult.OwnerChanged, await service.DeletePictureAsync(picture.Id, null, default));
        Assert.Equal(part.Id, (await db.Documents.AsNoTracking().SingleAsync(item => item.Id == document.Id)).PartId);
        Assert.Equal(part.Id, (await db.Pictures.AsNoTracking().SingleAsync(item => item.Id == picture.Id)).PartId);
        Assert.Equal(other.Id, (await db.Documents.AsNoTracking().SingleAsync(item => item.Id == otherDocument.Id)).PartId);
        Assert.Equal(other.Id, (await db.Pictures.AsNoTracking().SingleAsync(item => item.Id == otherPicture.Id)).PartId);
        Assert.True(await reservations.CancelAsync(part.Id, id, "Document", actor, ["editor"], default));
        Assert.Equal(LegacyAttachmentResult.Completed, await service.DeleteDocumentAsync(document.Id, part.Id, default));
        Assert.Equal(LegacyAttachmentResult.Completed, await service.DeletePictureAsync(picture.Id, part.Id, default));
    }

    [SqlApprovalWorkflowFact]
    public async Task Mutations_IndependentFlagsAndTerminalReservation_PreserveConfiguredBehavior()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var pending = new ProductPart("Pending", "", "", "", DateTime.UtcNow);
        var completed = new ProductPart("Completed", "", "", "", DateTime.UtcNow);
        var submitted = new ProductPart("Submitted", "", "", "", DateTime.UtcNow);
        db.ProductParts.AddRange(pending, completed, submitted);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("owner", "test", "Owner");
        var reservations = new PartUploadReservationService(options);
        await reservations.ReserveAsync(pending.Id, Guid.NewGuid(), "Document", actor, ["editor"], default);
        Assert.Equal(LegacyAttachmentResult.Completed, await Guard(options, true, false).CreateDocumentAsync(Document(pending.Id), default));
        var id = Guid.NewGuid();
        await reservations.ReserveAsync(completed.Id, id, "Document", actor, ["editor"], default);
        await new PartReservedUploadService(options).CompleteDocumentAsync(completed.Id, id, Document(completed.Id), actor, ["editor"], default);
        Assert.Equal(LegacyAttachmentResult.Completed, await Guard(options, false, true).CreatePictureAsync(Picture(completed.Id), default));
        Assert.Equal(LegacyAttachmentResult.Completed, await Guard(options, false, true).CreateDocumentAsync(Document(null), default));
        await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(submitted.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)], actor, ["editor"], null, default);
        Assert.Equal(LegacyAttachmentResult.Submitted, await Guard(options, true, true).CreateDocumentAsync(Document(submitted.Id), default));
        Assert.Equal(LegacyAttachmentResult.Completed, await Guard(options, false, true).CreateDocumentAsync(Document(submitted.Id), default));
    }

    [SqlApprovalWorkflowFact]
    public async Task CreateDocumentAsync_ReservationCommitsFirst_ReturnsPendingUpload()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Reservation first", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var gate = new AcquiredLockInterceptor();
        var reservation = new PartUploadReservationService(CreateOptions(gate)).ReserveAsync(part.Id, Guid.NewGuid(), "Picture", new ApprovalActor("owner", "test", "Owner"), ["editor"], default);
        var observer = new LockAttemptInterceptor();
        Task<LegacyAttachmentResult>? upload = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            upload = Guard(CreateOptions(observer), false, true).CreateDocumentAsync(Document(part.Id), default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(upload.IsCompleted);
        }
        finally { gate.Release.TrySetResult(); }
        Assert.False(await reservation);
        Assert.Equal(LegacyAttachmentResult.PendingUpload, await upload!);
        Assert.False(await db.Documents.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task ReserveAsync_AttachmentCommitsFirst_ReservesChangedPart()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Attachment first", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var gate = new AcquiredLockInterceptor();
        var upload = Guard(CreateOptions(gate), false, true).CreateDocumentAsync(Document(part.Id), default);
        var observer = new LockAttemptInterceptor();
        var id = Guid.NewGuid();
        Task<bool>? reservation = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            reservation = new PartUploadReservationService(CreateOptions(observer)).ReserveAsync(part.Id, id, "Picture", new ApprovalActor("owner", "test", "Owner"), ["editor"], default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(reservation.IsCompleted);
        }
        finally { gate.Release.TrySetResult(); }
        Assert.Equal(LegacyAttachmentResult.Completed, await upload);
        Assert.False(await reservation!);
        Assert.True(await db.Documents.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
        Assert.True(await db.PartUploadReservations.AsNoTracking().AnyAsync(item => item.Id == id && !item.IsCancelled));
    }

    private static Document Document(int? partId)
    {
        var document = new Document("sheet.pdf", DateTime.UtcNow, "", partId);
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        return document;
    }

    private static Picture Picture(int? partId)
    {
        var picture = new Picture($"pending-{Guid.NewGuid():N}.png", DateTime.UtcNow, "", partId);
        picture.SetBlob(new PictureBlob([1], [2], "image/png"));
        return picture;
    }

    private static LegacyAttachmentProtectionService Guard(DbContextOptions<ApplicationDbContext> options, bool protection, bool coordination) =>
        new(options, new LegacyAttachmentProtection(protection ? "true" : "false"), new UploadReservationCoordination(coordination ? "true" : "false"));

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

    private sealed class AcquiredLockInterceptor : DbCommandInterceptor
    {
        internal TaskCompletionSource Acquired { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData, DbDataReader result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDLOCK", StringComparison.Ordinal))
            {
                Acquired.TrySetResult();
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }
            return result;
        }
    }

    private sealed class LockAttemptInterceptor : DbCommandInterceptor
    {
        internal TaskCompletionSource Attempting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDLOCK", StringComparison.Ordinal)) Attempting.TrySetResult();
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
