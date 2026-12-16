using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class SqlChangeRequestApplicationTests
{
    [SqlApprovalWorkflowFact]
    public async Task ApplyAsync_ConcurrentAttemptsAndRollback_ProducesOneAuditedSuccessor()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection, sql => sql.EnableRetryOnFailure()).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Before", "Original", "Maker", "Model", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("actor", "test", "Test user");
        var steps = new[] { new ApprovalStepDefinition("applied", "Applied", ["approver", "admin"], true) };
        var initial = await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(part.Id, steps, actor, ["editor"], null, default);
        var version = (await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == initial)).RowVersion;
        await new ApprovalDecisionService(options, TimeProvider.System).DecideAsync(initial, version, "applied", "Ok", actor, ["approver"], null, default);
        version = (await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == initial)).RowVersion;
        var service = new PartChangeRequestService(options, TimeProvider.System, new LockedPartChangeService(options, TimeProvider.System));
        var request = await service.CreateAsync(part.Id, "Change part", actor, ["READER"], default);
        await service.ReviewAsync(request.Id, true, null, actor, ["APPROVER"], default);
        var unchanged = new ProductPartDetails("Before", "Original", "Maker", "Model", part.ApplicationDate);
        var changed = unchanged with { Name = "After" };
        Assert.Null(await service.ApplyAsync(request.Id, initial, version, unchanged, actor, ["ADMIN"], null, default));
        Assert.Equal("Accepted", (await service.GetAsync(request.Id, default))!.Status);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ApplyAsync(request.Id, initial, version, changed, actor, ["reader"], null, default));
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => service.ApplyAsync(request.Id, initial, new byte[8], changed, actor, ["admin"], null, default));
        var failingOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection)
            .AddInterceptors(new FailAppliedSaveInterceptor()).Options;
        var failing = new PartChangeRequestService(failingOptions, TimeProvider.System, new LockedPartChangeService(failingOptions, TimeProvider.System));
        await Assert.ThrowsAsync<InvalidOperationException>(() => failing.ApplyAsync(request.Id, initial, version, changed, actor, ["admin"], null, default));
        Assert.Equal("Accepted", (await service.GetAsync(request.Id, default))!.Status);
        Assert.Equal("Before", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        Assert.True((await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == initial)).IsCurrent);
        Assert.Single(await db.PartSubmissionAudits.AsNoTracking().Where(item => item.PartId == part.Id).ToListAsync());

        var holder = new HoldLockInterceptor();
        var observer = new ObserveLockInterceptor();
        var holdingOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).AddInterceptors(holder).Options;
        var observingOptions = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).AddInterceptors(observer).Options;
        var holdingService = new PartChangeRequestService(holdingOptions, TimeProvider.System, new LockedPartChangeService(holdingOptions, TimeProvider.System));
        var observingService = new PartChangeRequestService(observingOptions, TimeProvider.System, new LockedPartChangeService(observingOptions, TimeProvider.System));
        var first = holdingService.ApplyAsync(request.Id, initial, version, changed, actor, ["admin"], null, default);
        Task<Guid?>? second = null;
        try
        {
            await holder.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            second = observingService.ApplyAsync(request.Id, initial, version, changed, actor, ["admin"], null, default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(second.IsCompleted);
        }
        finally
        {
            holder.Release.TrySetResult();
        }
        var successorId = (await first)!.Value;
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await second!);
        var applied = (await service.GetAsync(request.Id, default))!;
        Assert.Equal("Applied", applied.Status);
        Assert.Equal(successorId, applied.AppliedSubmissionId);
        var audit = await db.PartSubmissionAudits.AsNoTracking().SingleAsync(item => item.SubmissionId == successorId);
        Assert.Equal(initial, audit.PreviousSubmissionId);
        Assert.Equal("Change part", audit.Reason);
        Assert.Equal(part.Id, audit.PartId);
        Assert.Equal("After", (await db.PartSubmissionSnapshots.AsNoTracking().SingleAsync(item => item.Id == successorId)).Name);
        Assert.Equal("After", (await db.ProductParts.AsNoTracking().SingleAsync(item => item.Id == part.Id)).Name);
        Assert.Equal(2, await db.PartSubmissionAudits.CountAsync(item => item.PartId == part.Id));
        var successor = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == successorId);
        Assert.True(successor.IsCurrent);
        Assert.True(successor.Restore().IsPartLocked);
        Assert.Equal("Pending", Assert.Single(successor.Restore().Steps).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ApplyAsync(request.Id, successorId, successor.RowVersion,
            changed with { Name = "Repeated" }, actor, ["admin"], null, default));
        Assert.Equal(2, await db.PartSubmissionAudits.CountAsync(item => item.PartId == part.Id));
    }

    private sealed class HoldLockInterceptor : DbCommandInterceptor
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

    private sealed class ObserveLockInterceptor : DbCommandInterceptor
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

    private sealed class FailAppliedSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context!.ChangeTracker.Entries<PartChangeRequest>()
                .Any(entry => entry.State == EntityState.Modified && entry.Entity.Status == "Applied"))
                throw new InvalidOperationException("Injected failure before saving applied request and audit.");
            return base.SavingChangesAsync(eventData, result, cancellationToken);
        }
    }
}
