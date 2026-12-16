using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Application.ProductParts;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public sealed class PartDraftServiceTests
{
    private static readonly ProductPartDetails Details = new("Part", "Description", "Maker", "Model", DateTime.UtcNow);

    [Theory]
    [InlineData("reader")]
    [InlineData("approver")]
    public async Task SaveAsync_UserWithoutEditingRole_RejectsBeforeDatabaseAccess(string role)
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CreateService().SaveAsync(1, Guid.NewGuid(), null, Details, [role], default));
    }

    [Theory]
    [InlineData("reader")]
    [InlineData("approver")]
    public async Task GetAsync_UserWithoutEditingRole_RejectsBeforeDatabaseAccess(string role)
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CreateService().GetAsync(1, [role], default));
    }

    [Fact]
    public async Task GetAsync_InvalidPartId_RejectsBeforeDatabaseAccess()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => CreateService().GetAsync(0, ["editor"], default));
    }

    [Fact]
    public async Task SaveAsync_InvalidVersion_RejectsBeforeDatabaseAccess()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => CreateService().SaveAsync(1, Guid.NewGuid(), [1], Details, ["editor"], default));
    }

    [Fact]
    public async Task SaveAsync_MissingName_RejectsBeforeDatabaseAccess()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => CreateService().SaveAsync(1, Guid.NewGuid(), null, Details with { Name = " " }, ["editor"], default));
    }

    [Theory]
    [InlineData("reader")]
    [InlineData("approver")]
    public async Task AddAttachmentAsync_UserWithoutEditingRole_RejectsBeforeDatabaseAccess(string role)
    {
        var attachment = new StoredDraftAttachment(Guid.NewGuid(), "Document", "file.pdf", "", "application/pdf", [1], [2]);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CreateService().AddAttachmentAsync(1, Guid.NewGuid(), new byte[8], attachment, [role], default));
    }

    [Theory]
    [InlineData("reader")]
    [InlineData("approver")]
    public async Task UpdateAttachmentMetadataAsync_UserWithoutEditingRole_RejectsBeforeDatabaseAccess(string role)
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CreateService().UpdateAttachmentMetadataAsync(1, Guid.NewGuid(), new byte[8], Guid.NewGuid(), "file", "", [role], default));
    }

    [Fact]
    public async Task UpdateAttachmentMetadataAsync_InvalidArguments_RejectsBeforeDatabaseAccess()
    {
        var service = CreateService();
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.UpdateAttachmentMetadataAsync(0, id, new byte[8], id, "file", "", ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAttachmentMetadataAsync(1, Guid.Empty, new byte[8], id, "file", "", ["editor"], default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => service.UpdateAttachmentMetadataAsync(1, id, null!, id, "file", "", ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAttachmentMetadataAsync(1, id, [1], id, "file", "", ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAttachmentMetadataAsync(1, id, new byte[8], Guid.Empty, "file", "", ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAttachmentMetadataAsync(1, id, new byte[8], id, " ", "", ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAttachmentMetadataAsync(1, id, new byte[8], id, new string('x', 201), "", ["editor"], default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => service.UpdateAttachmentMetadataAsync(1, id, new byte[8], id, "file", null!, ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.UpdateAttachmentMetadataAsync(1, id, new byte[8], id, "file", new string('x', 2001), ["editor"], default));
    }

    [Theory]
    [InlineData("reader")]
    [InlineData("approver")]
    public async Task ReplaceAttachmentContentAsync_UserWithoutEditingRole_RejectsBeforeDatabaseAccess(string role)
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CreateService().ReplaceAttachmentContentAsync(1, Guid.NewGuid(), new byte[8], Guid.NewGuid(), "Picture", "image/png", [1], [2], [role], default));
    }

    [Fact]
    public async Task ReplaceAttachmentContentAsync_InvalidArguments_RejectsBeforeDatabaseAccess()
    {
        var service = CreateService();
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.ReplaceAttachmentContentAsync(0, id, new byte[8], id, "Picture", "image/png", [1], [2], ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReplaceAttachmentContentAsync(1, Guid.Empty, new byte[8], id, "Picture", "image/png", [1], [2], ["editor"], default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => service.ReplaceAttachmentContentAsync(1, id, null!, id, "Picture", "image/png", [1], [2], ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReplaceAttachmentContentAsync(1, id, [1], id, "Picture", "image/png", [1], [2], ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReplaceAttachmentContentAsync(1, id, new byte[8], Guid.Empty, "Picture", "image/png", [1], [2], ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReplaceAttachmentContentAsync(1, id, new byte[8], id, "Other", "image/png", [1], [2], ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReplaceAttachmentContentAsync(1, id, new byte[8], id, "Picture", " ", [1], [2], ["editor"], default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => service.ReplaceAttachmentContentAsync(1, id, new byte[8], id, "Picture", "image/png", null!, [2], ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReplaceAttachmentContentAsync(1, id, new byte[8], id, "Picture", "image/png", [], [2], ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReplaceAttachmentContentAsync(1, id, new byte[8], id, "Picture", "image/png", [1], new byte[10 * 1024 * 1024 + 1], ["editor"], default));
    }

    [Theory]
    [InlineData("reader")]
    [InlineData("approver")]
    public async Task RemoveAttachmentAsync_UserWithoutEditingRole_RejectsBeforeDatabaseAccess(string role)
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CreateService().RemoveAttachmentAsync(1, Guid.NewGuid(), new byte[8], Guid.NewGuid(), [role], default));
    }

    [Fact]
    public async Task RemoveAttachmentAsync_InvalidArguments_RejectsBeforeDatabaseAccess()
    {
        var service = CreateService();
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.RemoveAttachmentAsync(0, id, new byte[8], id, ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.RemoveAttachmentAsync(1, Guid.Empty, new byte[8], id, ["editor"], default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => service.RemoveAttachmentAsync(1, id, null!, id, ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.RemoveAttachmentAsync(1, id, [1], id, ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.RemoveAttachmentAsync(1, id, new byte[8], Guid.Empty, ["editor"], default));
    }

    [Theory]
    [InlineData("reader")]
    [InlineData("approver")]
    public async Task SetBaselineAttachmentRemovedAsync_UserWithoutEditingRole_RejectsBeforeDatabaseAccess(string role)
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => CreateService().SetBaselineAttachmentRemovedAsync(1, Guid.NewGuid(), new byte[8], "Document", 1, true, [role], default));
    }

    [Fact]
    public async Task SetBaselineAttachmentRemovedAsync_InvalidArguments_RejectsBeforeDatabaseAccess()
    {
        var service = CreateService();
        var id = Guid.NewGuid();
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SetBaselineAttachmentRemovedAsync(0, id, new byte[8], "Document", 1, true, ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SetBaselineAttachmentRemovedAsync(1, Guid.Empty, new byte[8], "Document", 1, true, ["editor"], default));
        await Assert.ThrowsAsync<ArgumentNullException>(() => service.SetBaselineAttachmentRemovedAsync(1, id, null!, "Document", 1, true, ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SetBaselineAttachmentRemovedAsync(1, id, [1], "Document", 1, true, ["editor"], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.SetBaselineAttachmentRemovedAsync(1, id, new byte[8], "Other", 1, true, ["editor"], default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SetBaselineAttachmentRemovedAsync(1, id, new byte[8], "Document", 0, true, ["editor"], default));
    }

    [Fact]
    public void MigrationScript_DraftRemovals_ProtectsMarkersAndReferencesSnapshot()
    {
        using var db = CreateContext();
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261214200000_AddPartDraftAttachments", "20261214210000_AddDraftAttachmentRemovals");
        var down = migrator.GenerateScript("20261214210000_AddDraftAttachmentRemovals", "20261214200000_AddPartDraftAttachments");
        Assert.Contains("CREATE TABLE [PartDraftAttachmentRemovals]", up);
        Assert.Contains("FOREIGN KEY ([SubmissionId], [Kind], [SourceId])", up);
        Assert.Contains("FOREIGN KEY ([SubmissionId], [PartId])", up);
        Assert.DoesNotContain("ON DELETE CASCADE", up);
        Assert.Contains("Cannot remove saved draft attachment exclusions", down);
    }

    [Fact]
    public void DraftAttachment_InvalidContent_RejectsAndDefensivelyCopiesBytes()
    {
        Assert.Throws<ArgumentException>(() => new StoredDraftAttachment(Guid.NewGuid(), "Other", "file", "", "type", [1], [2]));
        Assert.Throws<ArgumentException>(() => new StoredDraftAttachment(Guid.NewGuid(), "Picture", "file", "", "type", [], [2]));
        Assert.Throws<ArgumentException>(() => new StoredDraftAttachment(Guid.NewGuid(), "Picture", "file", "", "type", [1], new byte[10 * 1024 * 1024 + 1]));
        var original = new byte[] { 1, 2 };
        var thumbnail = new byte[] { 3 };
        var attachment = new StoredDraftAttachment(Guid.NewGuid(), "Picture", "photo.png", "notes", "image/png", original, thumbnail);
        original[0] = 9;
        thumbnail[0] = 9;
        attachment.GetOriginalBytes()[0] = 8;
        Assert.Equal(new byte[] { 1, 2 }, attachment.GetOriginalBytes());
        Assert.Equal(new byte[] { 3 }, attachment.GetThumbnailBytes());
    }

    [Fact]
    public void MigrationScript_DraftAttachments_RestrictsDeletionAndProtectsFiles()
    {
        using var db = CreateContext();
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261214190000_AddPartMetadataDrafts", "20261214200000_AddPartDraftAttachments");
        var down = migrator.GenerateScript("20261214200000_AddPartDraftAttachments", "20261214190000_AddPartMetadataDrafts");
        Assert.Contains("CREATE TABLE [PartDraftAttachments]", up);
        Assert.Contains("[OriginalBytes] varbinary(max) NOT NULL", up);
        Assert.DoesNotContain("ON DELETE CASCADE", up);
        Assert.Contains("Cannot remove saved draft attachments", down);
    }

    [Fact]
    public void MigrationScript_DraftSchema_UsesRowVersionAndProtectsSavedDrafts()
    {
        using var db = CreateContext();
        var migrator = db.GetService<IMigrator>();
        var up = migrator.GenerateScript("20261214180000_AddPartChangeAuditLink", "20261214190000_AddPartMetadataDrafts");
        var down = migrator.GenerateScript("20261214190000_AddPartMetadataDrafts", "20261214180000_AddPartChangeAuditLink");

        Assert.Contains("CREATE TABLE [PartDrafts]", up);
        Assert.Contains("[RowVersion] rowversion NOT NULL", up);
        Assert.Contains("FOREIGN KEY ([SubmissionId], [PartId])", up);
        Assert.Contains("Cannot remove part drafts while saved drafts exist", down);
    }

    private static ApplicationDbContext CreateContext() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlServer("Server=localhost;Database=OfflineOnly;Trusted_Connection=True;TrustServerCertificate=True").Options);

    private static PartDraftService CreateService() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlServer("Server=localhost;Database=OfflineOnly;Trusted_Connection=True;TrustServerCertificate=True").Options);
}
