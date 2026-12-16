using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;
using QualityPilot.Infrastructure.Repositories;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class LegacyPartDeletionServiceTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("false", false)]
    [InlineData("TRUE", true)]
    public void Protection_ValidSetting_UsesConfiguredValue(string? setting, bool expected)
    {
        Assert.Equal(expected, new LegacyPartDeletionProtection(setting).IsEnabled);
    }

    [Theory]
    [InlineData("")]
    [InlineData("yes")]
    public void Protection_InvalidSetting_Throws(string setting)
    {
        Assert.Throws<InvalidOperationException>(() => new LegacyPartDeletionProtection(setting));
    }

    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_SubmittedAndUnsubmittedParts_EnforcesLockAndPreservesLegacyRelations()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (!string.Equals(target.InitialCatalog, "QualityPilot_CopilotApprovalLock_20261214", StringComparison.Ordinal) ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
        {
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        }
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        var noWait = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection)
            .AddInterceptors(new NoWaitPartLockInterceptor()).Options;
        var failAfterSave = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection)
            .AddInterceptors(new FailAfterDeleteInterceptor()).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Product", "", "", "", DateTime.UtcNow);
        var part = new ProductPart("Unsubmitted", "", "", "", DateTime.UtcNow);
        part.Products.Add(product);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var document = new Document("file.pdf", DateTime.UtcNow, "", part.Id, productId: product.Id);
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        var picture = new Picture("image.png", DateTime.UtcNow, "", part.Id, productId: product.Id);
        picture.SetBlob(new PictureBlob([3], [4], "image/png"));
        db.Documents.Add(document);
        db.Pictures.Add(picture);
        await db.SaveChangesAsync();
        var legacy = new ProductPartService(new ProductPartRepository(db), new ProductRepository(db));
        var service = new LegacyPartDeletionService(options, legacy, new LegacyPartDeletionProtection("true"));
        var competing = new LegacyPartDeletionService(noWait, legacy, new LegacyPartDeletionProtection("true"));
        Assert.Equal(LegacyPartDeletionResult.NotFound, await service.DeleteAsync(int.MaxValue, default));

        await using (var writer = new ApplicationDbContext(options))
        {
            await using var transaction = await writer.Database.BeginTransactionAsync();
            var locked = await writer.ProductParts.SingleAsync(item => item.Id == part.Id);
            locked.Update("Uncommitted", locked.Description, locked.Manufacturer, locked.Designation, locked.ApplicationDate);
            await writer.SaveChangesAsync();
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => competing.DeleteAsync(part.Id, default));
            Assert.Equal(1222, Assert.IsType<SqlException>(error.InnerException).Number);
            await transaction.RollbackAsync();
        }
        var failing = new LegacyPartDeletionService(failAfterSave, legacy, new LegacyPartDeletionProtection("true"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failing.DeleteAsync(part.Id, default));
        await using var verify = new ApplicationDbContext(options);
        Assert.True(await verify.ProductParts.AnyAsync(item => item.Id == part.Id));
        Assert.Equal(part.Id, (await verify.Documents.AsNoTracking().SingleAsync(item => item.Id == document.Id)).PartId);
        Assert.Equal(LegacyPartDeletionResult.Deleted, await service.DeleteAsync(part.Id, default));
        Assert.False(await verify.ProductParts.AnyAsync(item => item.Id == part.Id));
        var keptDocument = await verify.Documents.AsNoTracking().Include(item => item.Blob).SingleAsync(item => item.Id == document.Id);
        var keptPicture = await verify.Pictures.AsNoTracking().Include(item => item.Blob).SingleAsync(item => item.Id == picture.Id);
        Assert.Null(keptDocument.PartId);
        Assert.Equal(product.Id, keptDocument.ProductId);
        Assert.Equal(new byte[] { 1 }, keptDocument.Blob!.OriginalBytes);
        Assert.Null(keptPicture.PartId);
        Assert.Equal(product.Id, keptPicture.ProductId);
        Assert.Equal(new byte[] { 3 }, keptPicture.Blob!.OriginalBytes);
        Assert.True(await verify.Products.AnyAsync(item => item.Id == product.Id));

        var submittedPart = new ProductPart("Submitted", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(submittedPart);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("tester", "test", "Tester");
        var steps = new[] { new ApprovalStepDefinition("applied", "Applied", ["approver"], true) };
        var submission = await new PartSubmissionService(options, TimeProvider.System)
            .SubmitAsync(submittedPart.Id, steps, actor, ["editor"], null, default);
        Assert.Equal(LegacyPartDeletionResult.Submitted, await service.DeleteAsync(submittedPart.Id, default));
        var sequence = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        await new ApprovalDecisionService(options, TimeProvider.System)
            .DecideAsync(submission, sequence.RowVersion, "applied", "Ok", actor, ["approver"], null, default);
        Assert.Equal(LegacyPartDeletionResult.Submitted, await service.DeleteAsync(submittedPart.Id, default));
        Assert.True(await verify.ProductParts.AnyAsync(item => item.Id == submittedPart.Id));
        Assert.True(await verify.PartSubmissionSnapshots.AnyAsync(item => item.Id == submission));
        Assert.True(await verify.PartSubmissionAudits.AnyAsync(item => item.SubmissionId == submission));

        var disabledPart = new ProductPart("Disabled", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(disabledPart);
        await db.SaveChangesAsync();
        var disabled = new LegacyPartDeletionService(options, legacy, new LegacyPartDeletionProtection(null));
        Assert.Equal(LegacyPartDeletionResult.Deleted, await disabled.DeleteAsync(disabledPart.Id, default));
        Assert.False(await verify.ProductParts.AnyAsync(item => item.Id == disabledPart.Id));
        Assert.Equal(LegacyPartDeletionResult.NotFound, await disabled.DeleteAsync(int.MaxValue, default));
    }

    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_CoordinationEnabledAndPendingUpload_RequiresTerminalReservation()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var pendingPart = new ProductPart("Pending", "", "", "", DateTime.UtcNow);
        var completedPart = new ProductPart("Completed", "", "", "", DateTime.UtcNow);
        var disabledPart = new ProductPart("Disabled coordination", "", "", "", DateTime.UtcNow);
        db.ProductParts.AddRange(pendingPart, completedPart, disabledPart);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("owner", "test", "Owner");
        var reservationService = new PartUploadReservationService(options);
        var pendingId = Guid.NewGuid();
        var completedId = Guid.NewGuid();
        await reservationService.ReserveAsync(pendingPart.Id, pendingId, "Document", actor, ["editor"], default);
        await reservationService.ReserveAsync(completedPart.Id, completedId, "Document", actor, ["editor"], default);
        await reservationService.ReserveAsync(disabledPart.Id, Guid.NewGuid(), "Document", actor, ["editor"], default);
        var document = new Document("sheet", DateTime.UtcNow, "", completedPart.Id);
        document.SetBlob(new DocumentBlob([1], [2], "text/plain"));
        await new PartReservedUploadService(options).CompleteDocumentAsync(completedPart.Id, completedId, document, actor, ["editor"], default);
        var legacy = new ProductPartService(new ProductPartRepository(db), new ProductRepository(db));
        var enabled = new LegacyPartDeletionService(options, legacy, new LegacyPartDeletionProtection(null), new UploadReservationCoordination("true"));
        var disabled = new LegacyPartDeletionService(options, legacy, new LegacyPartDeletionProtection("true"), new UploadReservationCoordination(null));
        Assert.Equal(LegacyPartDeletionResult.PendingUpload, await enabled.DeleteAsync(pendingPart.Id, default));
        Assert.True(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == pendingPart.Id));
        Assert.True(await reservationService.CancelAsync(pendingPart.Id, pendingId, "Document", actor, ["editor"], default));
        Assert.Equal(LegacyPartDeletionResult.Deleted, await enabled.DeleteAsync(pendingPart.Id, default));
        Assert.Equal(LegacyPartDeletionResult.Deleted, await enabled.DeleteAsync(completedPart.Id, default));
        Assert.Equal(LegacyPartDeletionResult.Deleted, await disabled.DeleteAsync(disabledPart.Id, default));
    }

    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_ReservationHoldingPartLock_SeesCommittedPendingUpload()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Reservation race", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("owner", "test", "Owner");
        var gate = new AcquiredLockInterceptor();
        var reservation = new PartUploadReservationService(CreateOptions(gate)).ReserveAsync(part.Id, Guid.NewGuid(), "Picture", actor, ["editor"], default);
        var legacy = new ProductPartService(new ProductPartRepository(db), new ProductRepository(db));
        var observer = new LockAttemptInterceptor();
        var service = new LegacyPartDeletionService(CreateOptions(observer), legacy, new LegacyPartDeletionProtection(null), new UploadReservationCoordination("true"));
        Task<LegacyPartDeletionResult>? deletion = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            deletion = service.DeleteAsync(part.Id, default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(deletion.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        Assert.False(await reservation);
        Assert.Equal(LegacyPartDeletionResult.PendingUpload, await deletion!);
        Assert.True(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task ReserveAsync_DeletionHoldingPartLock_RejectsMissingPart()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Deletion race", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var legacy = new ProductPartService(new ProductPartRepository(db), new ProductRepository(db));
        var gate = new AcquiredLockInterceptor();
        var deletion = new LegacyPartDeletionService(CreateOptions(gate), legacy, new LegacyPartDeletionProtection(null), new UploadReservationCoordination("true")).DeleteAsync(part.Id, default);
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
        finally
        {
            gate.Release.TrySetResult();
        }
        Assert.Equal(LegacyPartDeletionResult.Deleted, await deletion);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => reservation!);
        Assert.False(await db.PartUploadReservations.AsNoTracking().AnyAsync(item => item.Id == id));
    }

    private static DbContextOptions<ApplicationDbContext> CreateOptions(DbCommandInterceptor? interceptor = null)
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

    private sealed class FailAfterDeleteInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Injected failure after delete and before commit.");
    }
}
