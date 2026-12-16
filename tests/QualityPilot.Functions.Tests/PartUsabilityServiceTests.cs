using Microsoft.EntityFrameworkCore;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public sealed class PartUsabilityServiceTests
{
    [Fact]
    public async Task GetAsync_InvalidPartId_RejectsBeforeDatabaseAccess()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => CreateService().GetAsync(0, ["reader"], default));
    }

    [Fact]
    public async Task GetAsync_MissingRoles_RejectsBeforeDatabaseAccess()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() => CreateService().GetAsync(1, null!, default));
    }

    [Theory]
    [InlineData("anonymous")]
    [InlineData("authenticated")]
    public async Task GetAsync_UntrustedRole_RejectsBeforeDatabaseAccess(string role)
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CreateService().GetAsync(1, [role], default));
    }

    private static PartUsabilityService CreateService()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=OfflineOnly;Trusted_Connection=True;TrustServerCertificate=True").Options;
        return new PartUsabilityService(options, TimeProvider.System);
    }
}
