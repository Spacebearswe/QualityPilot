using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Application.Products;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;
using QualityPilot.Infrastructure.Repositories;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class PartCreationRequestTests
{
    private static readonly ApprovalActor Actor = new("create-user", "test", "User");
    private static readonly ProductPartDetails Details = new("Part", " description ", null, " model ", new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc));

    [Fact]
    public void ModelSnapshot_CreationRequests_MatchesRuntimeModel()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=unused;Integrated Security=true;TrustServerCertificate=true").Options;
        using var db = new ApplicationDbContext(options);
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model;
        var initialized = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot, designTime: true);
        var model = db.GetService<IDesignTimeModel>().Model;
        var differences = db.GetService<IMigrationsModelDiffer>().GetDifferences(initialized.GetRelationalModel(), model.GetRelationalModel());
        Assert.DoesNotContain(differences, operation => operation switch
        {
            TableOperation table => table.Name == "PartCreationRequests",
            ColumnOperation column => column.Table == "PartCreationRequests",
            AddCheckConstraintOperation constraint => constraint.Table == "PartCreationRequests",
            DropCheckConstraintOperation constraint => constraint.Table == "PartCreationRequests",
            _ => false
        });
    }

    [SqlApprovalWorkflowFact]
    public async Task CreateAsync_MatchingRetries_ReturnOriginalSnapshotAfterDeletion()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Creation product", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var service = new PartCreationRequestService(options);
        var id = Guid.NewGuid();
        var first = await service.CreateAsync(product.Id, id, Details, Actor, ["editor"], default);
        Assert.NotNull(first.Part);
        Assert.Equal("description", first.Part.Description);
        Assert.Equal("", first.Part.Manufacturer);
        Assert.Equal(" model ".Trim(), first.Part.Designation);
        Assert.Equal(first, await service.CreateAsync(product.Id, id, Details with { Description = "description" }, Actor, ["admin"], default));
        Assert.Equal(first, await service.CancelAsync(product.Id, id, Details, Actor, ["editor"], default));
        Assert.Equal(first, await service.GetAsync(product.Id, id, Actor, ["editor"], default));
        Assert.Null(await service.GetAsync(product.Id, id, Actor with { UserId = "Create-user" }, ["admin"], default));
        Assert.Null(await service.GetAsync(product.Id, id, Actor with { IdentityProvider = "TEST" }, ["admin"], default));
        await Assert.ThrowsAsync<PartCreationConflictException>(() => service.CreateAsync(product.Id, id, Details with { Name = "Different" }, Actor, ["editor"], default));
        await Assert.ThrowsAsync<PartCreationConflictException>(() => service.CreateAsync(product.Id, id, Details, Actor with { UserId = "Create-user" }, ["editor"], default));
        await Assert.ThrowsAsync<PartCreationConflictException>(() => service.CancelAsync(product.Id + 1, id, Details, Actor, ["editor"], default));
        await db.ProductParts.Where(part => part.Id == first.Part.Id).ExecuteDeleteAsync();
        await db.Products.Where(item => item.Id == product.Id).ExecuteDeleteAsync();
        Assert.Equal(first, await service.CreateAsync(product.Id, id, Details, Actor, ["editor"], default));
        Assert.False(await db.ProductParts.AnyAsync(part => part.Id == first.Part.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task CancelAsync_BeforeCreate_FencesDelayedRequestWithoutProduct()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var service = new PartCreationRequestService(options);
        var id = Guid.NewGuid();
        var cancelled = await service.CancelAsync(int.MaxValue, id, Details, Actor, ["editor"], default);
        Assert.Null(cancelled.Part);
        Assert.Equal(cancelled, await service.CreateAsync(int.MaxValue, id, Details, Actor, ["editor"], default));
        Assert.Equal(cancelled, await service.CancelAsync(int.MaxValue, id, Details, Actor, ["editor"], default));
        await Assert.ThrowsAsync<PartCreationConflictException>(() => service.CreateAsync(int.MaxValue, id, Details with { Name = "Changed" }, Actor, ["editor"], default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAsync(int.MaxValue, id, Actor, ["reader"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CancelAsync(int.MaxValue, Guid.Empty, Details, Actor, ["editor"], default));
        var missing = Guid.NewGuid();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.CreateAsync(int.MaxValue, missing, Details, Actor, ["editor"], default));
        Assert.Null(await service.GetAsync(int.MaxValue, missing, Actor, ["editor"], default));
    }

    [SqlApprovalWorkflowFact]
    public async Task CreateAsync_ConcurrentMatchingRequests_CommitOnlyOnePart()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Concurrent creation", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var gate = new LockGate();
        var observer = new LockObserver();
        var id = Guid.NewGuid();
        var first = new PartCreationRequestService(CreateOptions(gate)).CreateAsync(product.Id, id, Details, Actor, ["editor"], default);
        Task<PartCreationOutcome>? second = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            second = new PartCreationRequestService(CreateOptions(observer)).CreateAsync(product.Id, id, Details, Actor, ["editor"], default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(second.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        var result = await first;
        Assert.Equal(result, await second!);
        Assert.Equal(1, await db.ProductParts.CountAsync(part => part.Products.Any(item => item.Id == product.Id)));
        Assert.Equal(1, await db.PartCreationRequests.CountAsync(item => item.Id == id));
    }

    [SqlApprovalWorkflowFact]
    public async Task CreateAsync_ConcurrentDifferentPayload_RejectsSecondRequest()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Conflicting creation", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var gate = new LockGate();
        var observer = new LockObserver();
        var id = Guid.NewGuid();
        var first = new PartCreationRequestService(CreateOptions(gate)).CreateAsync(product.Id, id, Details, Actor, ["editor"], default);
        Task<PartCreationOutcome>? second = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            second = new PartCreationRequestService(CreateOptions(observer)).CreateAsync(product.Id, id, Details with { Name = "Different" }, Actor, ["editor"], default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(second.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        await first;
        await Assert.ThrowsAsync<PartCreationConflictException>(() => second!);
        Assert.Equal(1, await db.ProductParts.CountAsync(part => part.Products.Any(item => item.Id == product.Id)));
    }

    [SqlApprovalWorkflowFact]
    public async Task CreateAndCancelAsync_ConcurrentRequests_FirstLockDeterminesOutcome()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Create and cancel", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        foreach (var cancelFirst in new[] { true, false })
        {
            var gate = new LockGate();
            var observer = new LockObserver();
            var id = Guid.NewGuid();
            var firstService = new PartCreationRequestService(CreateOptions(gate));
            var secondService = new PartCreationRequestService(CreateOptions(observer));
            var first = cancelFirst
                ? firstService.CancelAsync(product.Id, id, Details, Actor, ["editor"], default)
                : firstService.CreateAsync(product.Id, id, Details, Actor, ["editor"], default);
            Task<PartCreationOutcome>? second = null;
            try
            {
                await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
                second = cancelFirst
                    ? secondService.CreateAsync(product.Id, id, Details, Actor, ["editor"], default)
                    : secondService.CancelAsync(product.Id, id, Details, Actor, ["editor"], default);
                await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
                Assert.False(second.IsCompleted);
            }
            finally
            {
                gate.Release.TrySetResult();
            }
            var outcome = await first;
            Assert.Equal(outcome, await second!);
            Assert.Equal(cancelFirst, outcome.Part is null);
        }
        Assert.Equal(1, await db.ProductParts.CountAsync(part => part.Products.Any(item => item.Id == product.Id)));
    }

    [SqlApprovalWorkflowFact]
    public async Task CreateAsync_RequestRecordInsertFails_RollsBackPartAndLink()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Rollback creation", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var id = Guid.NewGuid();
        var service = new PartCreationRequestService(CreateOptions(new FailRecordInsert()));
        var error = await Assert.ThrowsAsync<DbUpdateException>(() => service.CreateAsync(product.Id, id, Details, Actor, ["editor"], default));
        Assert.IsType<InvalidOperationException>(error.InnerException);
        Assert.False(await db.ProductParts.AnyAsync(part => part.Products.Any(item => item.Id == product.Id)));
        Assert.False(await db.PartCreationRequests.AnyAsync(item => item.Id == id));
    }

    [SqlApprovalWorkflowFact]
    public async Task CreateAsync_CommitResponseLost_MatchingRetryReturnsOriginalPart()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Lost commit response", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var id = Guid.NewGuid();
        var service = new PartCreationRequestService(CreateOptions(new FailAfterCommit()));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync(product.Id, id, Details, Actor, ["editor"], default));
        var result = await new PartCreationRequestService(options).CreateAsync(product.Id, id, Details, Actor, ["editor"], default);
        Assert.NotNull(result.Part);
        Assert.Equal(1, await db.ProductParts.CountAsync(part => part.Products.Any(item => item.Id == product.Id)));
        Assert.True(await db.ProductParts.AnyAsync(part => part.Id == result.Part.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task CreateAsync_TransientFailureAfterCommit_AutomaticallyReplaysOriginalResult()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Automatic retry", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var id = Guid.NewGuid();
        var interceptor = new RetryableFailureAfterCommit();
        var service = new PartCreationRequestService(CreateOptions(interceptor, retry: true));
        var result = await service.CreateAsync(product.Id, id, Details, Actor, ["editor"], default);
        Assert.Equal(2, interceptor.CommitCount);
        Assert.NotNull(result.Part);
        Assert.Equal(result, await service.GetAsync(product.Id, id, Actor, ["editor"], default));
        Assert.Equal(1, await db.PartCreationRequests.CountAsync(item => item.Id == id));
        Assert.Equal(1, await db.ProductParts.CountAsync(item => item.Products.Any(owner => owner.Id == product.Id)));
        Assert.True(await db.ProductParts.AnyAsync(item => item.Id == result.Part.Id && item.Products.Any(owner => owner.Id == product.Id)));
    }

    [SqlApprovalWorkflowFact]
    public async Task CreateAsync_TransientFailureBeforeCommit_RetriesAfterRollback()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Retry before commit", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var id = Guid.NewGuid();
        var interceptor = new RetryableRecordInsertFailure();
        var result = await new PartCreationRequestService(CreateOptions(interceptor, retry: true)).CreateAsync(product.Id, id, Details, Actor, ["editor"], default);
        Assert.Equal(2, interceptor.InsertCount);
        Assert.NotNull(result.Part);
        Assert.Equal(1, await db.PartCreationRequests.CountAsync(item => item.Id == id));
        Assert.Equal(1, await db.ProductParts.CountAsync(item => item.Products.Any(owner => owner.Id == product.Id)));
        Assert.True(await db.ProductParts.AnyAsync(item => item.Id == result.Part.Id && item.Products.Any(owner => owner.Id == product.Id)));
    }

    [SqlApprovalWorkflowFact]
    public async Task CancelAsync_TransientFailureAfterCommit_AutomaticallyReplaysTombstone()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var interceptor = new RetryableFailureAfterCommit();
        var service = new PartCreationRequestService(CreateOptions(interceptor, retry: true));
        var id = Guid.NewGuid();
        var cancelled = await service.CancelAsync(int.MaxValue, id, Details, Actor, ["editor"], default);
        Assert.Equal(2, interceptor.CommitCount);
        Assert.Null(cancelled.Part);
        Assert.Equal(cancelled, await service.CreateAsync(int.MaxValue, id, Details, Actor, ["editor"], default));
        Assert.Equal(1, await db.PartCreationRequests.CountAsync(item => item.Id == id));
    }

    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_CreationHasNotCommitted_WaitsAndLeavesRetainedResult()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Creation before deletion", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var gate = new CommitGate();
        var observer = new ProductReadObserver();
        var id = Guid.NewGuid();
        var creation = new PartCreationRequestService(CreateOptions(gate)).CreateAsync(product.Id, id, Details, Actor, ["editor"], default);
        Task<LegacyProductDeletionResult>? deletion = null;
        await using var deleteDb = new ApplicationDbContext(options);
        try
        {
            await gate.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
            var deletionService = new LegacyProductDeletionService(CreateOptions(observer), new ProductService(new ProductRepository(deleteDb)), new LegacyProductDeletionProtection("true"));
            deletion = deletionService.DeleteAsync(product.Id, default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(deletion.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        var created = await creation;
        Assert.NotNull(created.Part);
        Assert.Equal(LegacyProductDeletionResult.Deleted, await deletion!);
        Assert.False(await db.Products.AsNoTracking().AnyAsync(item => item.Id == product.Id));
        Assert.True(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == created.Part.Id));
        Assert.Equal(created, await new PartCreationRequestService(options).CreateAsync(product.Id, id, Details, Actor, ["editor"], default));
    }

    [SqlApprovalWorkflowFact]
    public async Task CreateAsync_DeletionHasNotCommitted_WaitsAndDoesNotCreatePart()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var product = new Product("Deletion before creation", "", "", "", DateTime.UtcNow);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var gate = new CommitGate();
        var observer = new ProductReadObserver();
        await using var deleteDb = new ApplicationDbContext(options);
        var deletionService = new LegacyProductDeletionService(CreateOptions(gate), new ProductService(new ProductRepository(deleteDb)), new LegacyProductDeletionProtection("true"));
        var deletion = deletionService.DeleteAsync(product.Id, default);
        var id = Guid.NewGuid();
        var details = Details with { Name = $"Deletion race {id}" };
        Task<PartCreationOutcome>? creation = null;
        try
        {
            await gate.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
            creation = new PartCreationRequestService(CreateOptions(observer)).CreateAsync(product.Id, id, details, Actor, ["editor"], default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(creation.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        Assert.Equal(LegacyProductDeletionResult.Deleted, await deletion);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => creation!);
        Assert.False(await db.PartCreationRequests.AsNoTracking().AnyAsync(item => item.Id == id));
        Assert.False(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Name == details.Name));
    }

    private static DbContextOptions<ApplicationDbContext> CreateOptions(IInterceptor? interceptor = null, bool retry = false)
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests require the dedicated localhost approval-lock database.");
        var builder = new DbContextOptionsBuilder<ApplicationDbContext>();
        if (retry) builder.UseSqlServer(connection, sql => sql.EnableRetryOnFailure(2, TimeSpan.FromMilliseconds(20), null));
        else builder.UseSqlServer(connection);
        if (interceptor is not null) builder.AddInterceptors(interceptor);
        return builder.Options;
    }

    private sealed class LockGate : DbCommandInterceptor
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

    private sealed class FailAfterCommit : DbTransactionInterceptor
    {
        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Simulated loss after commit.");
    }

    private sealed class RetryableFailureAfterCommit : DbTransactionInterceptor
    {
        internal int CommitCount { get; private set; }
        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            CommitCount++;
            if (CommitCount == 1) throw new TimeoutException("Simulated timeout after commit.");
            return Task.CompletedTask;
        }
    }

    private sealed class CommitGate : DbTransactionInterceptor
    {
        internal TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override async ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
            TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
        {
            Reached.TrySetResult();
            await Release.Task.WaitAsync(cancellationToken);
            return result;
        }
    }

    private sealed class ProductReadObserver : DbCommandInterceptor
    {
        internal TaskCompletionSource Attempting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM [Products]", StringComparison.Ordinal)) Attempting.TrySetResult();
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class RetryableRecordInsertFailure : DbCommandInterceptor
    {
        internal int InsertCount { get; private set; }
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO [PartCreationRequests]", StringComparison.Ordinal))
            {
                InsertCount++;
                if (InsertCount == 1) throw new TimeoutException("Simulated timeout before commit.");
            }
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class FailRecordInsert : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT INTO [PartCreationRequests]", StringComparison.Ordinal))
                throw new InvalidOperationException("Simulated request-record failure.");
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class LockObserver : DbCommandInterceptor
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
