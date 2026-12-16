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
public sealed class LegacyPartProductLinkServiceTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("false", false)]
    [InlineData("TRUE", true)]
    public void Protection_ValidSetting_UsesConfiguredValue(string? setting, bool expected) =>
        Assert.Equal(expected, new LegacyPartProductLinkProtection(setting).IsEnabled);

    [Theory]
    [InlineData("")]
    [InlineData("yes")]
    public void Protection_InvalidSetting_Throws(string setting) =>
        Assert.Throws<InvalidOperationException>(() => new LegacyPartProductLinkProtection(setting));

    [SqlApprovalWorkflowFact]
    public async Task ChangeAsync_SubmittedAndUnsubmittedParts_EnforcesSharedLockAndRetainsLinks()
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
        var fail = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection)
            .AddInterceptors(new FailAfterSaveInterceptor()).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Part", "", "", "", DateTime.UtcNow);
        var product = new Product("Product", "", "", "", DateTime.UtcNow);
        var otherProduct = new Product("Other", "", "", "", DateTime.UtcNow);
        var driftProduct = new Product("Drift target", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        db.Products.AddRange(product, otherProduct, driftProduct);
        await db.SaveChangesAsync();
        var legacy = new ProductPartService(new ProductPartRepository(db), new ProductRepository(db));
        var guard = new LegacyPartProductLinkService(options, legacy, new LegacyPartProductLinkProtection("true"));
        var competing = new LegacyPartProductLinkService(noWait, legacy, new LegacyPartProductLinkProtection("true"));
        Assert.Equal(LegacyPartProductLinkResult.NotFound, await guard.ChangeAsync(int.MaxValue, product.Id, true, default));
        Assert.Equal(LegacyPartProductLinkResult.NotFound, await guard.ChangeAsync(part.Id, int.MaxValue, true, default));
        await using (var writer = new ApplicationDbContext(options))
        {
            await using var tx = await writer.Database.BeginTransactionAsync();
            var locked = await writer.ProductParts.SingleAsync(item => item.Id == part.Id);
            locked.Update("Uncommitted", "", "", "", locked.ApplicationDate);
            await writer.SaveChangesAsync();
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => competing.ChangeAsync(part.Id, product.Id, true, default));
            Assert.Equal(1222, Assert.IsType<SqlException>(error.InnerException).Number);
            await tx.RollbackAsync();
        }
        var failing = new LegacyPartProductLinkService(fail, legacy, new LegacyPartProductLinkProtection("true"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failing.ChangeAsync(part.Id, product.Id, true, default));
        await using var verify = new ApplicationDbContext(options);
        Assert.False(await verify.ProductParts.Where(item => item.Id == part.Id).AnyAsync(item => item.Products.Any(p => p.Id == product.Id)));
        Assert.Equal(LegacyPartProductLinkResult.Completed, await guard.ChangeAsync(part.Id, product.Id, true, default));
        Assert.Equal(LegacyPartProductLinkResult.Completed, await guard.ChangeAsync(part.Id, product.Id, true, default));
        Assert.True(await verify.ProductParts.Where(item => item.Id == part.Id).AnyAsync(item => item.Products.Any(p => p.Id == product.Id)));
        Assert.Equal(LegacyPartProductLinkResult.Completed, await guard.ChangeAsync(part.Id, product.Id, false, default));
        Assert.Equal(LegacyPartProductLinkResult.Completed, await guard.ChangeAsync(part.Id, product.Id, false, default));
        Assert.False(await verify.ProductParts.Where(item => item.Id == part.Id).AnyAsync(item => item.Products.Any(p => p.Id == product.Id)));
        Assert.Equal(LegacyPartProductLinkResult.Completed, await guard.ChangeAsync(part.Id, product.Id, true, default));

        var actor = new ApprovalActor("tester", "test", "Tester");
        var steps = new[] { new ApprovalStepDefinition("applied", "Applied", ["approver"], true) };
        var submission = await new PartSubmissionService(options, TimeProvider.System)
            .SubmitAsync(part.Id, steps, actor, ["editor"], null, default);
        Assert.Equal(LegacyPartProductLinkResult.Submitted, await guard.ChangeAsync(part.Id, product.Id, false, default));
        Assert.Equal(LegacyPartProductLinkResult.Completed, await guard.ChangeAsync(part.Id, otherProduct.Id, true, default));
        var sequence = await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        await new ApprovalDecisionService(options, TimeProvider.System)
            .DecideAsync(submission, sequence.RowVersion, "applied", "Ok", actor, ["approver"], null, default);
        Assert.Equal(LegacyPartProductLinkResult.Submitted, await guard.ChangeAsync(part.Id, product.Id, false, default));
        Assert.Equal(LegacyPartProductLinkResult.Completed, await guard.ChangeAsync(part.Id, otherProduct.Id, true, default));
        Assert.True(await verify.ProductParts.Where(item => item.Id == part.Id).AnyAsync(item => item.Products.Any(p => p.Id == product.Id)));
        Assert.True(await verify.ProductParts.Where(item => item.Id == part.Id).AnyAsync(item => item.Products.Any(p => p.Id == otherProduct.Id)));
        Assert.Equal("Ok", (await verify.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission)).Restore().Steps.Single().Status);

        await using (var drift = new ApplicationDbContext(options))
        {
            var changed = await drift.ProductParts.SingleAsync(item => item.Id == part.Id);
            changed.Update("Drifted", "", "", "", changed.ApplicationDate);
            await drift.SaveChangesAsync();
        }
        Assert.Equal(LegacyPartProductLinkResult.SnapshotMismatch, await guard.ChangeAsync(part.Id, driftProduct.Id, true, default));
        Assert.False(await verify.ProductParts.Where(item => item.Id == part.Id).AnyAsync(item => item.Products.Any(p => p.Id == driftProduct.Id)));
        await using (var missing = new ApplicationDbContext(options))
        {
            var changed = await missing.ProductParts.SingleAsync(item => item.Id == part.Id);
            changed.Update("Part", "", "", "", changed.ApplicationDate);
            missing.PartSubmissionSnapshots.Remove(await missing.PartSubmissionSnapshots.SingleAsync(item => item.Id == submission));
            await missing.SaveChangesAsync();
        }
        Assert.Equal(LegacyPartProductLinkResult.SnapshotMismatch, await guard.ChangeAsync(part.Id, driftProduct.Id, true, default));
        Assert.False(await verify.ProductParts.Where(item => item.Id == part.Id).AnyAsync(item => item.Products.Any(p => p.Id == driftProduct.Id)));

        var disabled = new LegacyPartProductLinkService(options, legacy, new LegacyPartProductLinkProtection(null));
        Assert.Equal(LegacyPartProductLinkResult.Completed, await disabled.ChangeAsync(part.Id, product.Id, false, default));
        Assert.False(await verify.ProductParts.Where(item => item.Id == part.Id).AnyAsync(item => item.Products.Any(p => p.Id == product.Id)));
    }

    [SqlApprovalWorkflowFact]
    public async Task ChangeAsync_PendingReservation_BlocksBothDirectionsUntilResolved()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Pending", "", "", "", DateTime.UtcNow);
        var linked = new Product("Linked", "", "", "", DateTime.UtcNow);
        var other = new Product("Other", "", "", "", DateTime.UtcNow);
        part.Products.Add(linked);
        db.ProductParts.Add(part);
        db.Products.Add(other);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("owner", "test", "Owner");
        var id = Guid.NewGuid();
        var reservations = new PartUploadReservationService(options);
        await reservations.ReserveAsync(part.Id, id, "Document", actor, ["editor"], default);
        var service = CreateGuard(db, options, false, true);
        Assert.Equal(LegacyPartProductLinkResult.NotFound, await service.ChangeAsync(part.Id, int.MaxValue, true, default));
        Assert.Equal(LegacyPartProductLinkResult.PendingUpload, await service.ChangeAsync(part.Id, other.Id, true, default));
        Assert.Equal(LegacyPartProductLinkResult.PendingUpload, await service.ChangeAsync(part.Id, linked.Id, false, default));
        Assert.True(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id && item.Products.Any(p => p.Id == linked.Id)));
        Assert.False(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id && item.Products.Any(p => p.Id == other.Id)));
        Assert.True(await reservations.CancelAsync(part.Id, id, "Document", actor, ["editor"], default));
        Assert.Equal(LegacyPartProductLinkResult.Completed, await service.ChangeAsync(part.Id, other.Id, true, default));
        Assert.Equal(LegacyPartProductLinkResult.Completed, await service.ChangeAsync(part.Id, linked.Id, false, default));
    }

    [SqlApprovalWorkflowFact]
    public async Task ChangeAsync_IndependentFlagsAndCompletedReservation_PreservesConfiguredBehavior()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var pendingPart = new ProductPart("Pending disabled", "", "", "", DateTime.UtcNow);
        var completedPart = new ProductPart("Completed", "", "", "", DateTime.UtcNow);
        var submittedPart = new ProductPart("Submitted", "", "", "", DateTime.UtcNow);
        var product = new Product("Product", "", "", "", DateTime.UtcNow);
        db.ProductParts.AddRange(pendingPart, completedPart, submittedPart);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("owner", "test", "Owner");
        var reservations = new PartUploadReservationService(options);
        await reservations.ReserveAsync(pendingPart.Id, Guid.NewGuid(), "Document", actor, ["editor"], default);
        Assert.Equal(LegacyPartProductLinkResult.Completed, await CreateGuard(db, options, true, false).ChangeAsync(pendingPart.Id, product.Id, true, default));
        var id = Guid.NewGuid();
        await reservations.ReserveAsync(completedPart.Id, id, "Document", actor, ["editor"], default);
        var document = new Document("completed.pdf", DateTime.UtcNow, "", completedPart.Id);
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        await new PartReservedUploadService(options).CompleteDocumentAsync(completedPart.Id, id, document, actor, ["editor"], default);
        await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(submittedPart.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)], actor, ["editor"], null, default);
        var coordinated = CreateGuard(db, options, false, true);
        Assert.Equal(LegacyPartProductLinkResult.Completed, await coordinated.ChangeAsync(completedPart.Id, product.Id, true, default));
        Assert.Equal(LegacyPartProductLinkResult.Completed, await coordinated.ChangeAsync(submittedPart.Id, product.Id, true, default));
        Assert.Equal(LegacyPartProductLinkResult.Submitted, await CreateGuard(db, options, true, true).ChangeAsync(submittedPart.Id, product.Id, false, default));
    }

    [SqlApprovalWorkflowFact]
    public async Task ChangeAsync_ReservationCommitsFirst_ReturnsPendingUpload()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Reservation first", "", "", "", DateTime.UtcNow);
        var product = new Product("Product", "", "", "", DateTime.UtcNow);
        part.Products.Add(product);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var gate = new AcquiredLockInterceptor();
        var reservation = new PartUploadReservationService(CreateOptions(gate)).ReserveAsync(part.Id, Guid.NewGuid(), "Picture", new ApprovalActor("owner", "test", "Owner"), ["editor"], default);
        var observer = new LockAttemptInterceptor();
        Task<LegacyPartProductLinkResult>? change = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            change = CreateGuard(db, CreateOptions(observer), false, true).ChangeAsync(part.Id, product.Id, false, default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(change.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        Assert.False(await reservation);
        Assert.Equal(LegacyPartProductLinkResult.PendingUpload, await change!);
        Assert.True(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id && item.Products.Any(p => p.Id == product.Id)));
    }

    [SqlApprovalWorkflowFact]
    public async Task ReserveAsync_UnlinkCommitsFirst_CanReserveRemainingPart()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Unlink first", "", "", "", DateTime.UtcNow);
        var product = new Product("Product", "", "", "", DateTime.UtcNow);
        part.Products.Add(product);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var gate = new AcquiredLockInterceptor();
        var change = CreateGuard(db, CreateOptions(gate), false, true).ChangeAsync(part.Id, product.Id, false, default);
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
        Assert.Equal(LegacyPartProductLinkResult.Completed, await change);
        Assert.False(await reservation!);
        Assert.True(await db.PartUploadReservations.AsNoTracking().AnyAsync(item => item.Id == id && !item.IsCancelled));
        Assert.False(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id && item.Products.Any(p => p.Id == product.Id)));
    }

    private static LegacyPartProductLinkService CreateGuard(ApplicationDbContext db, DbContextOptions<ApplicationDbContext> options, bool protection, bool coordination) =>
        new(options, new ProductPartService(new ProductPartRepository(db), new ProductRepository(db)),
            new LegacyPartProductLinkProtection(protection ? "true" : "false"), new UploadReservationCoordination(coordination ? "true" : "false"));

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

    private sealed class FailAfterSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Injected failure after association save and before commit.");
    }
}
