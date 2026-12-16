using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Domain.Interfaces;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public class ApprovalAuditTests
{
    private static readonly ApprovalActor Actor = new("user-1", "aad", "alice@example.com");

    [Fact]
    public async Task CreateAndUpdate_ValidChanges_RecordActorAndRetainHistoryOnDelete()
    {
        var repository = new ApprovalRepository();
        var service = new UseApprovalService(repository, new TypeRepository(), new PartRepository());

        var created = await service.CreateAsync(new CreateUseApprovalDetails(3, 7, "", "", null), Actor, default);
        var first = Assert.Single(repository.History);
        Assert.Equal(3, first.PartId);
        Assert.Equal("Created", first.EventType);
        Assert.Null(first.PreviousStatus);
        Assert.Equal("Pending", first.NewStatus);
        Assert.Equal("user-1", first.UserId);
        Assert.Equal(created.CreatedAt, first.OccurredAt);

        await service.UpdateAsync(0, new UpdateUseApprovalDetails(7, "Ok", "", "", "Reviewed"), Actor, default);
        var change = repository.History.Last();
        Assert.Equal(2, repository.History.Count);
        Assert.Equal(first.ApprovalAuditId, change.ApprovalAuditId);
        Assert.Equal("Pending", change.PreviousStatus);
        Assert.Equal("Ok", change.NewStatus);
        Assert.Equal("Reviewed", change.Reason);
        Assert.Equal("alice@example.com", repository.Approval!.ApprovedBy);
        Assert.Equal(repository.Approval.ApprovedAt, change.OccurredAt);

        await service.UpdateAsync(0, new UpdateUseApprovalDetails(7, "Ok", "changed", "", null), Actor, default);
        Assert.Equal(2, repository.History.Count);
        Assert.True(await service.DeleteAsync(0, default));
        Assert.Null(repository.Approval);
        Assert.Equal(2, repository.History.Count);
    }

    [Fact]
    public async Task CreateAsync_InvalidActor_RejectsWithoutWriting()
    {
        var repository = new ApprovalRepository();
        var service = new UseApprovalService(repository, new TypeRepository(), new PartRepository());
        await Assert.ThrowsAsync<ArgumentException>(() => service.CreateAsync(
            new CreateUseApprovalDetails(3, 7, "", "", null), new ApprovalActor("", "aad", "Alice"), default));
        Assert.Null(repository.Approval);
        Assert.Empty(repository.History);
    }

    [Fact]
    public void MigrationScript_HistoryMigration_ContainsRetentionAndConcurrencySchema()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=OfflineOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        using var db = new ApplicationDbContext(options);
        var migrations = db.GetService<IMigrationsAssembly>().Migrations;
        Assert.Contains("20261214105000_AddApprovalHistory", migrations.Keys);
        var sql = db.GetService<IMigrator>().GenerateScript("20261214102228_AddUseApprovalStatusAndCreatedAt", "20261214105000_AddApprovalHistory");
        Assert.Contains("CREATE TABLE [ApprovalHistory]", sql);
        Assert.Contains("[RowVersion] rowversion NOT NULL", sql);
        Assert.DoesNotContain("FOREIGN KEY ([ApprovalAuditId])", sql);
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model;
        var initialized = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot, designTime: true);
        var current = db.GetService<IDesignTimeModel>().Model;
        var differences = db.GetService<IMigrationsModelDiffer>().GetDifferences(initialized.GetRelationalModel(), current.GetRelationalModel());
        Assert.True(differences.Count == 0, string.Join(", ", differences.Select(operation => operation switch
        {
            ColumnOperation column => $"{operation.GetType().Name}: {column.Table}.{column.Name}",
            _ => operation.GetType().Name
        })));
    }

    private sealed class ApprovalRepository : IUseApprovalRepository
    {
        public UseApproval? Approval { get; private set; }
        public List<ApprovalHistory> History { get; } = [];
        public Task<List<UseApproval>> GetAllAsync(CancellationToken ct) => Task.FromResult(Approval is null ? new List<UseApproval>() : [Approval]);
        public Task<UseApproval?> GetByIdAsync(int id, CancellationToken ct) => Task.FromResult(Approval);
        public Task<List<ApprovalHistory>> GetHistoryForPartAsync(int id, CancellationToken ct) => Task.FromResult(History.Where(item => item.PartId == id).ToList());
        public Task AddAsync(UseApproval approval, CancellationToken ct) { Approval = approval; return Task.CompletedTask; }
        public Task AddHistoryAsync(ApprovalHistory history, CancellationToken ct) { History.Add(history); return Task.CompletedTask; }
        public void Remove(UseApproval approval) => Approval = null;
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class TypeRepository : IApprovalTypeRepository
    {
        public Task<ApprovalType?> GetByIdAsync(int id, CancellationToken ct) => Task.FromResult<ApprovalType?>(id == 7 ? new ApprovalType("Type", "") : null);
        public Task<List<ApprovalType>> GetAllAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasApprovalsAsync(int id, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(ApprovalType type, CancellationToken ct) => throw new NotSupportedException();
        public void Remove(ApprovalType type) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class PartRepository : IProductPartRepository
    {
        public Task<ProductPart?> GetByIdAsync(int id, CancellationToken ct) => Task.FromResult<ProductPart?>(id == 3 ? new ProductPart("Part", "", "", "", DateTime.UtcNow) : null);
        public Task<List<ProductPart>> GetAllAsync(CancellationToken ct) => throw new NotSupportedException();
        public Task<ProductPart?> GetByIdWithProductsAsync(int id, CancellationToken ct) => throw new NotSupportedException();
        public Task<List<ProductPart>> GetByProductIdAsync(int id, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(ProductPart part, CancellationToken ct) => throw new NotSupportedException();
        public void Remove(ProductPart part) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => throw new NotSupportedException();
    }
}
