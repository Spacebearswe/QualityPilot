using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.Products;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;
using QualityPilot.Infrastructure.Repositories;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class LegacyProductDeletionServiceTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("false", false)]
    [InlineData("TRUE", true)]
    public void Protection_ValidSetting_UsesConfiguredValue(string? setting, bool expected) =>
        Assert.Equal(expected, new LegacyProductDeletionProtection(setting).IsEnabled);

    [Theory]
    [InlineData("")]
    [InlineData("yes")]
    public void Protection_InvalidSetting_Throws(string setting) =>
        Assert.Throws<InvalidOperationException>(() => new LegacyProductDeletionProtection(setting));

    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_AffectedSubmittedParts_RejectsEachRelationshipType()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Submitted", "", "", "", DateTime.UtcNow);
        var link = new Product("Linked", "", "", "", DateTime.UtcNow);
        var pictureProduct = new Product("Picture owner", "", "", "", DateTime.UtcNow);
        var documentProduct = new Product("Document owner", "", "", "", DateTime.UtcNow);
        part.Products.Add(link);
        db.ProductParts.Add(part);
        db.Products.AddRange(pictureProduct, documentProduct);
        await db.SaveChangesAsync();
        var picture = new Picture("guard.png", DateTime.UtcNow, "", part.Id, productId: pictureProduct.Id);
        var document = new Document("guard.pdf", DateTime.UtcNow, "", part.Id, productId: documentProduct.Id);
        picture.SetBlob(new PictureBlob([1], [2], "image/png"));
        document.SetBlob(new DocumentBlob([3], [4], "application/pdf"));
        db.Pictures.Add(picture);
        db.Documents.Add(document);
        await db.SaveChangesAsync();
        await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(part.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)],
            new ApprovalActor("tester", "test", "Tester"), ["editor"], null, default);
        var service = CreateService(db, options, true);

        foreach (var id in new[] { link.Id, pictureProduct.Id, documentProduct.Id })
        {
            Assert.Equal(LegacyProductDeletionResult.Submitted, await service.DeleteAsync(id, default));
            Assert.True(await db.Products.AsNoTracking().AnyAsync(item => item.Id == id));
        }
        Assert.True(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id && item.Products.Any(product => product.Id == link.Id)));
        Assert.Equal(pictureProduct.Id, (await db.Pictures.AsNoTracking().SingleAsync(item => item.Id == picture.Id)).ProductId);
        Assert.Equal(documentProduct.Id, (await db.Documents.AsNoTracking().SingleAsync(item => item.Id == document.Id)).ProductId);
    }

    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_UnsubmittedAndDisabledGuard_PreservesLegacyDeletionBehavior()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var open = new ProductPart("Open", "", "", "", DateTime.UtcNow);
        var submitted = new ProductPart("Submitted", "", "", "", DateTime.UtcNow);
        var product = new Product("Unsubmitted", "", "", "", DateTime.UtcNow);
        var disabledProduct = new Product("Disabled", "", "", "", DateTime.UtcNow);
        open.Products.Add(product);
        submitted.Products.Add(disabledProduct);
        db.ProductParts.AddRange(open, submitted);
        await db.SaveChangesAsync();
        var picture = new Picture("open.png", DateTime.UtcNow, "", open.Id, productId: product.Id);
        picture.SetBlob(new PictureBlob([1], [2], "image/png"));
        db.Pictures.Add(picture);
        await db.SaveChangesAsync();
        await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(submitted.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)],
            new ApprovalActor("tester", "test", "Tester"), ["editor"], null, default);
        var guarded = CreateService(db, options, true);
        Assert.Equal(LegacyProductDeletionResult.NotFound, await guarded.DeleteAsync(int.MaxValue, default));
        Assert.Equal(LegacyProductDeletionResult.Deleted, await guarded.DeleteAsync(product.Id, default));
        Assert.False(await db.Products.AsNoTracking().AnyAsync(item => item.Id == product.Id));
        Assert.Null((await db.Pictures.AsNoTracking().SingleAsync(item => item.Id == picture.Id)).ProductId);
        Assert.False(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == open.Id && item.Products.Any(p => p.Id == product.Id)));
        var disabled = CreateService(db, options, false);
        Assert.Equal(LegacyProductDeletionResult.Deleted, await disabled.DeleteAsync(disabledProduct.Id, default));
        Assert.False(await db.Products.AsNoTracking().AnyAsync(item => item.Id == disabledProduct.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_LockedPartOrFailureBeforeCommit_DoesNotDeleteProduct()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Locked", "", "", "", DateTime.UtcNow);
        var product = new Product("Product", "", "", "", DateTime.UtcNow);
        part.Products.Add(product);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var noWait = CreateOptions(new NoWaitInterceptor());
        await using (var holder = new ApplicationDbContext(options))
        {
            await using var transaction = await holder.Database.BeginTransactionAsync();
            await holder.ProductParts.FromSqlInterpolated($"SELECT * FROM [ProductParts] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {part.Id}").AsNoTracking().ToListAsync();
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService(db, noWait, true).DeleteAsync(product.Id, default));
            Assert.Equal(1222, Assert.IsType<SqlException>(exception.InnerException).Number);
            await transaction.RollbackAsync();
        }
        var failure = CreateOptions(new FailAfterSaveInterceptor());
        await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService(db, failure, true).DeleteAsync(product.Id, default));
        Assert.True(await db.Products.AsNoTracking().AnyAsync(item => item.Id == product.Id));
        Assert.True(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id && item.Products.Any(p => p.Id == product.Id)));
    }

    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_ConcurrentNewAssociations_ProtectsRelationshipRangesUntilCommit()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var existing = new ProductPart("Existing", "", "", "", DateTime.UtcNow);
        var newPart = new ProductPart("New association", "", "", "", DateTime.UtcNow);
        var product = new Product("Concurrent", "", "", "", DateTime.UtcNow);
        existing.Products.Add(product);
        db.ProductParts.AddRange(existing, newPart);
        await db.SaveChangesAsync();
        var pause = new PauseAtPartLockInterceptor();
        var deletion = CreateService(db, CreateOptions(pause), true).DeleteAsync(product.Id, default);
        try
        {
            await pause.Reached.Task.WaitAsync(TimeSpan.FromSeconds(15));
            await using var concurrent = new ApplicationDbContext(options);
            await concurrent.Database.OpenConnectionAsync();
            await concurrent.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 0");
            var linkError = await Assert.ThrowsAsync<SqlException>(() => concurrent.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO [ProductProductParts] ([ProductId], [ProductPartId]) VALUES ({product.Id}, {newPart.Id})"));
            Assert.Equal(1222, linkError.Number);
            var picture = new Picture("concurrent.png", DateTime.UtcNow, "", newPart.Id, productId: product.Id);
            picture.SetBlob(new PictureBlob([1], [2], "image/png"));
            concurrent.Pictures.Add(picture);
            var pictureError = await Assert.ThrowsAsync<InvalidOperationException>(() => concurrent.SaveChangesAsync());
            Assert.Equal(1222, Assert.IsType<SqlException>(Assert.IsType<DbUpdateException>(pictureError.InnerException).InnerException).Number);
            concurrent.ChangeTracker.Clear();
            var document = new Document("concurrent.pdf", DateTime.UtcNow, "", newPart.Id, productId: product.Id);
            document.SetBlob(new DocumentBlob([3], [4], "application/pdf"));
            concurrent.Documents.Add(document);
            var documentError = await Assert.ThrowsAsync<InvalidOperationException>(() => concurrent.SaveChangesAsync());
            Assert.Equal(1222, Assert.IsType<SqlException>(Assert.IsType<DbUpdateException>(documentError.InnerException).InnerException).Number);
        }
        finally
        {
            pause.Release.TrySetResult();
        }
        Assert.Equal(LegacyProductDeletionResult.Deleted, await deletion);
        Assert.False(await db.Products.AsNoTracking().AnyAsync(item => item.Id == product.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_PendingReservationForAssociatedPart_RejectsEachRelationshipTypeUntilCancelled()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Pending", "", "", "", DateTime.UtcNow);
        var link = new Product("Linked", "", "", "", DateTime.UtcNow);
        var pictureProduct = new Product("Picture owner", "", "", "", DateTime.UtcNow);
        var documentProduct = new Product("Document owner", "", "", "", DateTime.UtcNow);
        part.Products.Add(link);
        db.ProductParts.Add(part);
        db.Products.AddRange(pictureProduct, documentProduct);
        await db.SaveChangesAsync();
        var picture = new Picture("guard.png", DateTime.UtcNow, "", part.Id, productId: pictureProduct.Id);
        var document = new Document("guard.pdf", DateTime.UtcNow, "", part.Id, productId: documentProduct.Id);
        picture.SetBlob(new PictureBlob([1], [2], "image/png"));
        document.SetBlob(new DocumentBlob([3], [4], "application/pdf"));
        db.Pictures.Add(picture);
        db.Documents.Add(document);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("owner", "test", "Owner");
        var id = Guid.NewGuid();
        var reservations = new PartUploadReservationService(options);
        await reservations.ReserveAsync(part.Id, id, "Document", actor, ["editor"], default);
        var service = new LegacyProductDeletionService(options, new ProductService(new ProductRepository(db)),
            new LegacyProductDeletionProtection(null), new UploadReservationCoordination("true"));
        foreach (var productId in new[] { link.Id, pictureProduct.Id, documentProduct.Id })
        {
            Assert.Equal(LegacyProductDeletionResult.PendingUpload, await service.DeleteAsync(productId, default));
            Assert.True(await db.Products.AsNoTracking().AnyAsync(item => item.Id == productId));
        }
        Assert.True(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id && item.Products.Any(product => product.Id == link.Id)));
        Assert.Equal(pictureProduct.Id, (await db.Pictures.AsNoTracking().SingleAsync(item => item.Id == picture.Id)).ProductId);
        Assert.Equal(documentProduct.Id, (await db.Documents.AsNoTracking().SingleAsync(item => item.Id == document.Id)).ProductId);
        Assert.True(await reservations.CancelAsync(part.Id, id, "Document", actor, ["editor"], default));
        foreach (var productId in new[] { link.Id, pictureProduct.Id, documentProduct.Id })
            Assert.Equal(LegacyProductDeletionResult.Deleted, await service.DeleteAsync(productId, default));
    }

    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_CoordinationDisabledWithPendingUpload_RetainsExistingBehavior()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Pending without coordination", "", "", "", DateTime.UtcNow);
        var product = new Product("Unprotected", "", "", "", DateTime.UtcNow);
        part.Products.Add(product);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        await new PartUploadReservationService(options).ReserveAsync(part.Id, Guid.NewGuid(), "Picture", new ApprovalActor("owner", "test", "Owner"), ["editor"], default);
        Assert.Equal(LegacyProductDeletionResult.Deleted, await CreateService(db, options, true).DeleteAsync(product.Id, default));
    }

    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_CoordinationEnabled_CompletedUploadAndDisabledSubmissionGuardDoNotBlock()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var completedPart = new ProductPart("Completed", "", "", "", DateTime.UtcNow);
        var submittedPart = new ProductPart("Submitted without protection", "", "", "", DateTime.UtcNow);
        var completedProduct = new Product("Completed product", "", "", "", DateTime.UtcNow);
        var submittedProduct = new Product("Submitted product", "", "", "", DateTime.UtcNow);
        completedPart.Products.Add(completedProduct);
        submittedPart.Products.Add(submittedProduct);
        db.ProductParts.AddRange(completedPart, submittedPart);
        await db.SaveChangesAsync();
        var actor = new ApprovalActor("owner", "test", "Owner");
        var id = Guid.NewGuid();
        await new PartUploadReservationService(options).ReserveAsync(completedPart.Id, id, "Document", actor, ["editor"], default);
        var document = new Document("completed.pdf", DateTime.UtcNow, "", completedPart.Id);
        document.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        await new PartReservedUploadService(options).CompleteDocumentAsync(completedPart.Id, id, document, actor, ["editor"], default);
        await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(submittedPart.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)], actor, ["editor"], null, default);
        var service = new LegacyProductDeletionService(options, new ProductService(new ProductRepository(db)),
            new LegacyProductDeletionProtection(null), new UploadReservationCoordination("true"));
        Assert.Equal(LegacyProductDeletionResult.Deleted, await service.DeleteAsync(completedProduct.Id, default));
        Assert.Equal(LegacyProductDeletionResult.Deleted, await service.DeleteAsync(submittedProduct.Id, default));
    }

    [SqlApprovalWorkflowFact]
    public async Task DeleteAsync_ReservationCommitsFirst_RejectsDeletion()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Concurrent", "", "", "", DateTime.UtcNow);
        var product = new Product("Concurrent product", "", "", "", DateTime.UtcNow);
        part.Products.Add(product);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var gate = new AcquiredLockInterceptor();
        var reservation = new PartUploadReservationService(CreateOptions(gate)).ReserveAsync(part.Id, Guid.NewGuid(), "Picture", new ApprovalActor("owner", "test", "Owner"), ["editor"], default);
        var observer = new LockAttemptInterceptor();
        var deletion = new LegacyProductDeletionService(CreateOptions(observer), new ProductService(new ProductRepository(db)),
            new LegacyProductDeletionProtection(null), new UploadReservationCoordination("true"));
        Task<LegacyProductDeletionResult>? result = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            result = deletion.DeleteAsync(product.Id, default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(result.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        Assert.False(await reservation);
        Assert.Equal(LegacyProductDeletionResult.PendingUpload, await result!);
        Assert.True(await db.Products.AsNoTracking().AnyAsync(item => item.Id == product.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task ReserveAsync_ProductDeletionCommitsFirst_CanReserveRemainingPart()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Deletion first", "", "", "", DateTime.UtcNow);
        var product = new Product("Deletion first product", "", "", "", DateTime.UtcNow);
        part.Products.Add(product);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var gate = new AcquiredLockInterceptor();
        var deletion = new LegacyProductDeletionService(CreateOptions(gate), new ProductService(new ProductRepository(db)),
            new LegacyProductDeletionProtection(null), new UploadReservationCoordination("true")).DeleteAsync(product.Id, default);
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
        Assert.Equal(LegacyProductDeletionResult.Deleted, await deletion);
        Assert.False(await reservation!);
        Assert.True(await db.ProductParts.AsNoTracking().AnyAsync(item => item.Id == part.Id));
        Assert.True(await db.PartUploadReservations.AsNoTracking().AnyAsync(item => item.Id == id && !item.IsCancelled));
        Assert.False(await db.Products.AsNoTracking().AnyAsync(item => item.Id == product.Id));
    }

    private static LegacyProductDeletionService CreateService(ApplicationDbContext db, DbContextOptions<ApplicationDbContext> options, bool enabled) =>
        new(options, new ProductService(new ProductRepository(db)), new LegacyProductDeletionProtection(enabled ? "true" : "false"));

    private static DbContextOptions<ApplicationDbContext> CreateOptions(IInterceptor? interceptor = null)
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

    private sealed class NoWaitInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDLOCK", StringComparison.Ordinal))
                command.CommandText = "SET LOCK_TIMEOUT 0; " + command.CommandText;
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class PauseAtPartLockInterceptor : DbCommandInterceptor
    {
        internal TaskCompletionSource Reached { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
            CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("UPDLOCK", StringComparison.Ordinal))
            {
                Reached.TrySetResult();
                await Release.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            }
            return await base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private sealed class FailAfterSaveInterceptor : SaveChangesInterceptor
    {
        public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
            CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("Injected failure after product deletion and before commit.");
    }
}
