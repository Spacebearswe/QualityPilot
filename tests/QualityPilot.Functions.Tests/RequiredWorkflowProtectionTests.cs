using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using QualityPilot.Infrastructure;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public sealed class RequiredWorkflowProtectionTests
{
    [Fact]
    public void AddInfrastructure_MissingSettings_EnablesAllSubmittedPartGuards()
    {
        var configuration = new ConfigurationBuilder().Build();
        using var provider = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        Assert.True(provider.GetRequiredService<LegacyPartMetadataProtection>().IsEnabled);
        Assert.True(provider.GetRequiredService<LegacyAttachmentProtection>().IsEnabled);
        Assert.True(provider.GetRequiredService<LegacyPartDeletionProtection>().IsEnabled);
        Assert.True(provider.GetRequiredService<LegacyProductDeletionProtection>().IsEnabled);
        Assert.True(provider.GetRequiredService<LegacyPartProductLinkProtection>().IsEnabled);
    }

    [Theory]
    [InlineData("ProtectLegacyPartMetadata", "false")]
    [InlineData("ProtectLegacyAttachments", "false")]
    [InlineData("ProtectLegacyPartDeletion", "false")]
    [InlineData("ProtectLegacyProductDeletion", "false")]
    [InlineData("ProtectLegacyPartProductLinks", "false")]
    [InlineData("ProtectLegacyAttachments", "invalid")]
    public void AddInfrastructure_UnsafeSetting_RejectsStartup(string name, string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [$"Workflow:{name}"] = value
        }).Build();
        var error = Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddInfrastructure(configuration));
        Assert.Contains($"Workflow:{name}", error.Message);
    }

    [Fact]
    public void AddInfrastructure_EnabledSettings_RegistersGuards()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Workflow:ProtectLegacyPartMetadata"] = "true",
            ["Workflow:ProtectLegacyAttachments"] = "TRUE"
        }).Build();
        using var provider = new ServiceCollection().AddInfrastructure(configuration).BuildServiceProvider();
        Assert.True(provider.GetRequiredService<LegacyPartMetadataProtection>().IsEnabled);
        Assert.True(provider.GetRequiredService<LegacyAttachmentProtection>().IsEnabled);
    }
}
