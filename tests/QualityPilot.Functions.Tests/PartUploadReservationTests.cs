using System.Data.Common;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class PartUploadReservationTests
{
    private static readonly ApprovalActor Actor = new("reservation-user", "test", "User");
    private static readonly ApprovalStepDefinition[] Steps = [new("applied", "Applied", ["approver"], true)];

    [SqlApprovalWorkflowFact]
    public async Task ReserveAsync_PendingReservation_BlocksTokenSubmissionUntilCancelled()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Reserved part", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var reservations = new PartUploadReservationService(options);
        var lookup = new PartUploadReservationLookup(options);
        var id = Guid.NewGuid();
        Assert.Null(await lookup.GetAsync(part.Id, id, Actor, ["editor"], default));
        Assert.False(await reservations.ReserveAsync(part.Id, id, "Document", Actor, ["editor"], default));
        Assert.False(await reservations.ReserveAsync(part.Id, id, "Document", Actor, ["editor"], default));
        Assert.Equal(new PartUploadReservationView(part.Id, id, "Document", "Pending", null), await lookup.GetAsync(part.Id, id, Actor, ["editor"], default));
        Assert.Equal(new PartUploadReservationView(part.Id, id, "Document", "Pending", null), await lookup.GetAsync(part.Id, id, Actor, ["admin"], default));
        Assert.Null(await lookup.GetAsync(part.Id, id, new ApprovalActor("Reservation-user", "test", "User"), ["editor"], default));
        Assert.Null(await lookup.GetAsync(part.Id, id, new ApprovalActor("reservation-user", "TEST", "User"), ["editor"], default));
        Assert.Null(await lookup.GetAsync(part.Id, id, new ApprovalActor("other-admin", "test", "Admin"), ["admin"], default));
        Assert.Null(await lookup.GetAsync(int.MaxValue, id, Actor, ["editor"], default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => lookup.GetAsync(part.Id, id, Actor, ["reader"], default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => lookup.GetAsync(part.Id, id, Actor, ["approver"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => lookup.GetAsync(part.Id, Guid.Empty, Actor, ["editor"], default));
        var token = (await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default))!;
        var service = new PartSubmissionService(options, TimeProvider.System, new LegacyAttachmentProtection("true"));
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitAsync(part.Id, Steps, Actor, ["editor"], null, default, Guid.NewGuid(), token));
        Assert.Contains("unresolved", error.Message);
        Assert.False(await db.ApprovalSequences.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
        Assert.True(await reservations.CancelAsync(part.Id, id, "Document", Actor, ["editor"], default));
        Assert.True(await reservations.CancelAsync(part.Id, id, "Document", Actor, ["editor"], default));
        Assert.True(await reservations.ReserveAsync(part.Id, id, "Document", Actor, ["editor"], default));
        Assert.Equal(new PartUploadReservationView(part.Id, id, "Document", "Cancelled", null), await lookup.GetAsync(part.Id, id, Actor, ["editor"], default));
        var requestId = Guid.NewGuid();
        Assert.Equal(requestId, await service.SubmitAsync(part.Id, Steps, Actor, ["editor"], null, default, requestId, token));
        await Assert.ThrowsAsync<UploadReservationConflictException>(() => reservations.ReserveAsync(part.Id, Guid.NewGuid(), "Picture", Actor, ["editor"], default));
    }

    [SqlApprovalWorkflowFact]
    public async Task CancelAsync_BeforeDelayedReservation_PreservesTombstoneAndIdentity()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Tombstone", "", "", "", DateTime.UtcNow);
        var otherPart = new ProductPart("Other", "", "", "", DateTime.UtcNow);
        db.ProductParts.AddRange(part, otherPart);
        await db.SaveChangesAsync();
        var service = new PartUploadReservationService(options);
        var id = Guid.NewGuid();
        Assert.True(await service.CancelAsync(part.Id, id, "Picture", Actor, ["editor"], default));
        Assert.True(await service.ReserveAsync(part.Id, id, "Picture", Actor, ["editor"], default));
        await Assert.ThrowsAsync<UploadReservationConflictException>(() => service.ReserveAsync(otherPart.Id, id, "Picture", Actor, ["editor"], default));
        await Assert.ThrowsAsync<UploadReservationConflictException>(() => service.ReserveAsync(part.Id, id, "Document", Actor, ["editor"], default));
        await Assert.ThrowsAsync<UploadReservationConflictException>(() => service.ReserveAsync(part.Id, id, "Picture", new ApprovalActor("other", "test", "Other"), ["editor"], default));
        await Assert.ThrowsAsync<UploadReservationConflictException>(() => service.CancelAsync(part.Id, id, "Picture", new ApprovalActor("reservation-user", "different", "User"), ["editor"], default));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CancelAsync(part.Id, id, "Picture", Actor, ["reader"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReserveAsync(part.Id, Guid.Empty, "Picture", Actor, ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReserveAsync(part.Id, Guid.NewGuid(), "Other", Actor, ["editor"], default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.ReserveAsync(int.MaxValue, Guid.NewGuid(), "Picture", Actor, ["editor"], default));
        var stored = await db.PartUploadReservations.AsNoTracking().SingleAsync(item => item.Id == id);
        Assert.True(stored.IsCancelled);
        Assert.Equal(part.Id, stored.PartId);
    }

    [SqlApprovalWorkflowFact]
    public async Task SubmitAsync_ReservationHoldsPartLock_SeesPendingReservation()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Race", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var token = (await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default))!;
        var gate = new AcquiredLockInterceptor();
        var reservation = new PartUploadReservationService(CreateOptions(gate)).ReserveAsync(part.Id, Guid.NewGuid(), "Document", Actor, ["editor"], default);
        var observer = new LockAttemptInterceptor();
        var submissionService = new PartSubmissionService(CreateOptions(observer), TimeProvider.System, new LegacyAttachmentProtection("true"));
        Task<Guid>? submission = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            submission = submissionService.SubmitAsync(part.Id, Steps, Actor, ["editor"], null, default, Guid.NewGuid(), token);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(submission.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        Assert.False(await reservation);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => submission!);
        Assert.Contains("unresolved", error.Message);
        Assert.False(await db.ApprovalSequences.AsNoTracking().AnyAsync(item => item.PartId == part.Id));
    }

    [SqlApprovalWorkflowFact]
    public async Task ReserveAsync_SubmissionHoldsPartLock_RejectsLateReservation()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Submission first", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var token = (await new PartContentTokenLookup(options, TimeProvider.System).GetAsync(part.Id, default))!;
        var gate = new AcquiredLockInterceptor();
        var submissionService = new PartSubmissionService(CreateOptions(gate), TimeProvider.System, new LegacyAttachmentProtection("true"));
        var submission = submissionService.SubmitAsync(part.Id, Steps, Actor, ["editor"], null, default, Guid.NewGuid(), token);
        var observer = new LockAttemptInterceptor();
        var service = new PartUploadReservationService(CreateOptions(observer));
        var id = Guid.NewGuid();
        Task<bool>? reservation = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            reservation = service.ReserveAsync(part.Id, id, "Picture", Actor, ["editor"], default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(reservation.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        var submissionId = await submission;
        var error = await Assert.ThrowsAsync<UploadReservationConflictException>(() => reservation!);
        Assert.Contains("submitted part", error.Message);
        Assert.False(await db.PartUploadReservations.AsNoTracking().AnyAsync(item => item.Id == id));
        Assert.True(await db.ApprovalSequences.AsNoTracking().AnyAsync(item => item.Id == submissionId));
    }

    [Fact]
    public void CoordinationSetting_InvalidOrMissingValue_ValidatesAndDefaultsOff()
    {
        Assert.False(new UploadReservationCoordination(null).IsEnabled);
        Assert.False(new UploadReservationCoordination("false").IsEnabled);
        Assert.True(new UploadReservationCoordination("true").IsEnabled);
        Assert.Throws<InvalidOperationException>(() => new UploadReservationCoordination("invalid"));
    }

    [Fact]
    public void AddInfrastructure_ConfiguredCoordination_RegistersEnabledServiceAndRejectsInvalidSetting()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Workflow:SinglePendingUploadReservation"] = "true"
        }).Build();
        using var provider = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        Assert.True(provider.GetRequiredService<UploadReservationCoordination>().IsEnabled);
        using var scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<PartUploadReservationService>());
        configuration["Workflow:SinglePendingUploadReservation"] = "invalid";
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddInfrastructure(configuration));
    }

    [SqlApprovalWorkflowFact]
    public async Task ReserveAsync_EnabledAndAnotherOwnerPending_RejectsUntilTerminalWithoutExposingOwner()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Coordinated", "", "", "", DateTime.UtcNow);
        var otherPart = new ProductPart("Independent", "", "", "", DateTime.UtcNow);
        db.ProductParts.AddRange(part, otherPart);
        await db.SaveChangesAsync();
        var service = new PartUploadReservationService(options, new UploadReservationCoordination("true"));
        var other = new ApprovalActor("another-user", "test", "Other");
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        Assert.False(await service.ReserveAsync(part.Id, first, "Document", Actor, ["editor"], default));
        Assert.False(await service.ReserveAsync(part.Id, first, "Document", Actor, ["editor"], default));
        var error = await Assert.ThrowsAsync<UploadReservationConflictException>(() => service.ReserveAsync(part.Id, second, "Picture", other, ["admin"], default));
        Assert.DoesNotContain(Actor.UserId, error.Message);
        Assert.False(await db.PartUploadReservations.AsNoTracking().AnyAsync(item => item.Id == second));
        Assert.False(await service.ReserveAsync(otherPart.Id, Guid.NewGuid(), "Picture", other, ["editor"], default));
        Assert.True(await service.CancelAsync(part.Id, second, "Picture", other, ["admin"], default));
        Assert.True(await service.ReserveAsync(part.Id, second, "Picture", other, ["admin"], default));
        Assert.True(await service.CancelAsync(part.Id, first, "Document", Actor, ["editor"], default));
        var third = Guid.NewGuid();
        Assert.False(await service.ReserveAsync(part.Id, third, "Document", other, ["admin"], default));
        var document = new Document("sheet", DateTime.UtcNow, "", part.Id);
        document.SetBlob(new DocumentBlob([1], [2], "text/plain"));
        await new PartReservedUploadService(options).CompleteDocumentAsync(part.Id, third, document, other, ["admin"], default);
        Assert.False(await service.ReserveAsync(part.Id, Guid.NewGuid(), "Picture", Actor, ["editor"], default));
    }

    [SqlApprovalWorkflowFact]
    public async Task ReserveAsync_DisabledWithPendingReservation_AllowsExistingBehavior()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Uncoordinated", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var service = new PartUploadReservationService(options);
        Assert.False(await service.ReserveAsync(part.Id, Guid.NewGuid(), "Document", Actor, ["editor"], default));
        Assert.False(await service.ReserveAsync(part.Id, Guid.NewGuid(), "Picture", Actor, ["editor"], default));
    }

    [SqlApprovalWorkflowFact]
    public async Task ReserveAsync_ConcurrentDistinctRequests_OnlyOneBecomesPending()
    {
        var options = CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Concurrent reservations", "", "", "", DateTime.UtcNow);
        db.ProductParts.Add(part);
        await db.SaveChangesAsync();
        var gate = new AcquiredLockInterceptor();
        var setting = new UploadReservationCoordination("true");
        var firstId = Guid.NewGuid();
        var secondId = Guid.NewGuid();
        var first = new PartUploadReservationService(CreateOptions(gate), setting).ReserveAsync(part.Id, firstId, "Document", Actor, ["editor"], default);
        var observer = new LockAttemptInterceptor();
        Task<bool>? second = null;
        try
        {
            await gate.Acquired.Task.WaitAsync(TimeSpan.FromSeconds(15));
            second = new PartUploadReservationService(CreateOptions(observer), setting).ReserveAsync(part.Id, secondId, "Picture", Actor, ["editor"], default);
            await observer.Attempting.Task.WaitAsync(TimeSpan.FromSeconds(15));
            Assert.False(second.IsCompleted);
        }
        finally
        {
            gate.Release.TrySetResult();
        }
        Assert.False(await first);
        await Assert.ThrowsAsync<UploadReservationConflictException>(() => second!);
        Assert.Equal(1, await db.PartUploadReservations.AsNoTracking().CountAsync(item => item.PartId == part.Id && !item.IsCancelled && item.AttachmentId == null));
        Assert.False(await db.PartUploadReservations.AsNoTracking().AnyAsync(item => item.Id == secondId));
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
}
