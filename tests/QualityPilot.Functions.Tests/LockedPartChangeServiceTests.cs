using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public sealed class LockedPartChangeServiceTests
{
    private static readonly ApprovalActor Actor = new("user", "test", "User");
    private static readonly ProductPartDetails Details = new("Part", "Description", "Maker", "Model", DateTime.UtcNow);
    private static readonly byte[] Version = [1, 2, 3, 4, 5, 6, 7, 8];

    [Theory]
    [InlineData("editor")]
    [InlineData("approver")]
    [InlineData("reader")]
    public async Task ChangeAsync_NonAdministrator_RejectsBeforeDatabaseAccess(string role)
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CreateService().ChangeAsync(1, Guid.NewGuid(), Version, Details, Actor, [role], null, default));
    }

    [Fact]
    public async Task ChangeAsync_InvalidVersion_RejectsBeforeDatabaseAccess()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => CreateService().ChangeAsync(1, Guid.NewGuid(), [1], Details, Actor, ["admin"], null, default));
    }

    [Fact]
    public async Task ChangeAsync_InvalidActor_RejectsBeforeDatabaseAccess()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => CreateService().ChangeAsync(1, Guid.NewGuid(), Version, Details, new ApprovalActor("", "test", "User"), ["admin"], null, default));
    }

    [Fact]
    public void MigrationScript_PartChangeAudit_PreservesPredecessorLinksOnRollback()
    {
        using var db = CreateContext();
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261214170000_AddCurrentApprovalVersion", "20261214180000_AddPartChangeAuditLink");
        var down = migrator.GenerateScript("20261214180000_AddPartChangeAuditLink", "20261214170000_AddCurrentApprovalVersion");

        Assert.Contains("[PreviousSubmissionId] uniqueidentifier NULL", up);
        Assert.Contains("Cannot remove part change audit links", down);
    }

    private static ApplicationDbContext CreateContext() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlServer("Server=localhost;Database=OfflineOnly;Trusted_Connection=True;TrustServerCertificate=True").Options);

    private static LockedPartChangeService CreateService() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlServer("Server=localhost;Database=OfflineOnly;Trusted_Connection=True;TrustServerCertificate=True").Options, TimeProvider.System);
}
