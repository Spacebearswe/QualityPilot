using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public class PartSubmissionServiceTests
{
    private static readonly ApprovalActor Actor = new("user-1", "aad", "Alice");
    private static readonly ApprovalStepDefinition[] Steps =
    [
        new("applied", "Applied", ["approver", "admin"], true),
        new("technical", "Technical", ["approver", "admin"], false),
        new("environmental", "Environmental", ["approver", "admin"], false)
    ];

    [Theory]
    [InlineData("reader")]
    [InlineData("approver")]
    [InlineData("authenticated")]
    public async Task SubmitAsync_UserWithoutEditingRole_RejectsBeforeDatabaseAccess(string role)
    {
        var service = CreateService();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SubmitAsync(3, Steps, Actor, [role], null, default));
    }

    [Fact]
    public async Task SubmitAsync_SequenceWithoutLockingStep_RejectsBeforeDatabaseAccess()
    {
        var service = CreateService();
        var steps = new[] { new ApprovalStepDefinition("review", "Review", ["approver"], false) };

        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(3, steps, Actor, ["editor"], null, default));
    }

    [Fact]
    public async Task SubmitAsync_InvalidActor_RejectsBeforeDatabaseAccess()
    {
        var service = CreateService();
        var actor = new ApprovalActor("", "aad", "Alice");

        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(3, Steps, actor, ["admin"], null, default));
    }

    [Fact]
    public async Task SubmitAsync_InvalidPartId_RejectsBeforeDatabaseAccess()
    {
        var service = CreateService();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SubmitAsync(0, Steps, Actor, ["editor"], null, default));
    }

    [Fact]
    public async Task SubmitAsync_DuplicateStepKeys_RejectsBeforeDatabaseAccess()
    {
        var service = CreateService();
        var steps = new[] { Steps[0], Steps[0] };

        await Assert.ThrowsAsync<ArgumentException>(() => service.SubmitAsync(3, steps, Actor, ["editor"], null, default));
    }

    private static PartSubmissionService CreateService()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=OfflineOnly;Trusted_Connection=True;TrustServerCertificate=True")
            .Options;
        return new PartSubmissionService(options, TimeProvider.System);
    }
}
