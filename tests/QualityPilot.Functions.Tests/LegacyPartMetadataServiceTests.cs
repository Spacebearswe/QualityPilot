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
public sealed class LegacyPartMetadataServiceTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("false", false)]
    [InlineData("TRUE", true)]
    public void Protection_ValidSetting_UsesConfiguredValue(string? setting, bool expected)
    {
        Assert.Equal(expected, new LegacyPartMetadataProtection(setting).IsEnabled);
    }

    [Theory]
    [InlineData("")]
    [InlineData("yes")]
    public void Protection_InvalidSetting_Throws(string setting)
    {
        Assert.Throws<InvalidOperationException>(() => new LegacyPartMetadataProtection(setting));
    }

    [SqlApprovalWorkflowFact]
    public async Task UpdateAsync_ConcurrentOrSubmittedPart_UsesSharedLockAndRejectsLegacyChange()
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
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Initial", "Original", "Maker", "Model", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var oldService = new ProductPartService(new ProductPartRepository(db), new ProductRepository(db));
        var service = new LegacyPartMetadataService(options, oldService, new LegacyPartMetadataProtection("true"));
        var competing = new LegacyPartMetadataService(noWait, oldService, new LegacyPartMetadataProtection("true"));
        var updated = new ProductPartDetails("Updated", "  description  ", null, " model ", part.ApplicationDate);

        Assert.Equal(LegacyPartMetadataResult.NotFound, await service.UpdateAsync(int.MaxValue, updated, default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAsync(part.Id, updated with { Name = " " }, default));
        await using (var writer = new ApplicationDbContext(options))
        {
            await using var transaction = await writer.Database.BeginTransactionAsync();
            var locked = await writer.ProductParts.SingleAsync(item => item.Id == part.Id);
            locked.Update("Uncommitted", locked.Description, locked.Manufacturer, locked.Designation, locked.ApplicationDate);
            await writer.SaveChangesAsync();
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => competing.UpdateAsync(part.Id, updated, default));
            Assert.Equal(1222, Assert.IsType<SqlException>(error.InnerException).Number);
            await transaction.RollbackAsync();
        }
        Assert.Equal(LegacyPartMetadataResult.Updated, await service.UpdateAsync(part.Id, updated, default));
        await using var verify = new ApplicationDbContext(options);
        var live = await verify.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id);
        Assert.Equal("Updated", live.Name);
        Assert.Equal("description", live.Description);
        Assert.Equal("", live.Manufacturer);
        Assert.Equal("model", live.Designation);

        var actor = new ApprovalActor("tester", "test", "Tester");
        var steps = new[] { new ApprovalStepDefinition("applied", "Applied", ["approver"], true) };
        var submission = await new PartSubmissionService(options, TimeProvider.System)
            .SubmitAsync(part.Id, steps, actor, ["editor"], null, default);
        Assert.Equal(LegacyPartMetadataResult.Submitted, await service.UpdateAsync(part.Id, updated with { Name = "Forbidden" }, default));
        Assert.Equal("Updated", (await verify.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        Assert.Equal("Updated", (await verify.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == submission)).Name);
        var sequence = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        await new ApprovalDecisionService(options, TimeProvider.System)
            .DecideAsync(submission, sequence.RowVersion, "applied", "Ok", actor, ["approver"], null, default);
        Assert.Equal(LegacyPartMetadataResult.Submitted, await service.UpdateAsync(part.Id, updated with { Name = "Forbidden" }, default));
        Assert.Equal("Updated", (await verify.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);

        var disabled = new LegacyPartMetadataService(options, oldService, new LegacyPartMetadataProtection(null));
        Assert.Equal(LegacyPartMetadataResult.Updated, await disabled.UpdateAsync(part.Id, updated with { Name = "Legacy behavior" }, default));
        Assert.Equal("Legacy behavior", (await verify.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        Assert.Equal("Updated", (await verify.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == submission)).Name);
    }

    [SqlApprovalWorkflowFact]
    public async Task UpdateAsync_PendingReservation_ReturnsConflictUntilCancelled()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Initial", "Original", "Maker", "Model", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("owner", "test", "Owner");
        var id = Guid.NewGuid();
        var reservations = new PartUploadReservationService(options);
        await reservations.ReserveAsync(part.Id, id, "Document", actor, ["editor"], default);
        var details = new ProductPartDetails("Changed", "New", "Maker", "Model", part.ApplicationDate);
        var guard = CreateGuard(db, options, false, true);
        Assert.Equal(LegacyPartMetadataResult.NotFound, await guard.UpdateAsync(int.MaxValue, details, default));
        await Assert.ThrowsAsync<ArgumentException>(() => guard.UpdateAsync(part.Id, details with { Name = " " }, default));
        Assert.Equal(LegacyPartMetadataResult.PendingUpload, await guard.UpdateAsync(part.Id, details, default));
        Assert.Equal(LegacyPartMetadataResult.PendingUpload, await guard.UpdateAsync(part.Id,
            new ProductPartDetails("Initial", "Original", "Maker", "Model", part.ApplicationDate), default));
        Assert.Equal("Initial", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        Assert.True(await reservations.CancelAsync(part.Id, id, "Document", actor, ["editor"], default));
        Assert.Equal(LegacyPartMetadataResult.Updated, await guard.UpdateAsync(part.Id, details, default));
        Assert.Equal("Changed", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
    }

    [SqlApprovalWorkflowFact]
    public async Task UpdateAsync_IndependentFlagsAndCompletedReservation_PreservesConfiguredBehavior()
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
        var pendingDetails = new ProductPartDetails("Pending updated", "", "", "", pending.ApplicationDate);
        Assert.Equal(LegacyPartMetadataResult.Updated, await CreateGuard(db, options, true, false).UpdateAsync(pending.Id, pendingDetails, default));
        var id = Guid.NewGuid();
        await reservations.ReserveAsync(completed.Id, id, "Document", actor, ["editor"], default);
        var document = new Document("completed.pdf", DateTime.UtcNow, "", completed.Id);
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        await new PartReservedUploadService(options).CompleteDocumentAsync(completed.Id, id, document, actor, ["editor"], default);
        await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(submitted.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)], actor, ["editor"], null, default);
        var coordinated = CreateGuard(db, options, false, true);
        Assert.Equal(LegacyPartMetadataResult.Updated, await coordinated.UpdateAsync(completed.Id,
            new ProductPartDetails("Completed updated", "", "", "", completed.ApplicationDate), default));
        var details = new ProductPartDetails("Submitted updated", "", "", "", submitted.ApplicationDate);
        Assert.Equal(LegacyPartMetadataResult.Submitted, await CreateGuard(db, options, true, true).UpdateAsync(submitted.Id, details, default));
        Assert.Equal(LegacyPartMetadataResult.Updated, await coordinated.UpdateAsync(submitted.Id, details, default));
    }

    [SqlApprovalWorkflowFact]
    public async Task UpdateAsync_ReservationCommitsFirst_ReturnsPendingUpload()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Before", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var gate = new AcquiredLockInterceptor();
        var reservation = new PartUploadReservationService(CreateOptions(gate)).ReserveAsync(part.Id, Guid.NewGuid(), "Picture", new ApprovalActor("owner", "test", "Owner"), ["editor"], default);
        var observer = new LockAttemptInterceptor();
        Task<LegacyPartMetadataResult>? update = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            update = CreateGuard(db, CreateOptions(observer), false, true).UpdateAsync(part.Id,
                new ProductPartDetails("After", "", "", "", part.ApplicationDate), default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(update.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        Assert.False(await reservation);
        Assert.Equal(LegacyPartMetadataResult.PendingUpload, await update!);
        Assert.Equal("Before", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
    }

    [SqlApprovalWorkflowFact]
    public async Task ReserveAsync_MetadataUpdateCommitsFirst_ReservesUpdatedPart()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Before", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var gate = new AcquiredLockInterceptor();
        var update = CreateGuard(db, CreateOptions(gate), false, true).UpdateAsync(part.Id,
            new ProductPartDetails("After", "", "", "", part.ApplicationDate), default);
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
        Assert.Equal(LegacyPartMetadataResult.Updated, await update);
        Assert.False(await reservation!);
        Assert.Equal("After", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        Assert.True(await db.PartUploadReservations.AsNoTracking().AnyAsync(item => item.Id == id && !item.IsCancelled));
    }

    private static LegacyPartMetadataService CreateGuard(ApplicationDbContext db, DbContextOptions<ApplicationDbContext> options, bool protection, bool coordination) =>
        new(options, new ProductPartService(new ProductPartRepository(db), new ProductRepository(db)),
            new LegacyPartMetadataProtection(protection ? "true" : "false"), new UploadReservationCoordination(coordination ? "true" : "false"));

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

        public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
            DbDataReader result, CancellationToken cancellationToken = default)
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
}
