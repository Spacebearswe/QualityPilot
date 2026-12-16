using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public class PartSnapshotTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Capture_ChangesToSourceFilesAndPart_PreservesDetailsAndIndependentBytes()
    {
        using var db = CreateContext();
        var part = CreatePart(db);
        var original = new byte[] { 1, 2, 3 };
        var thumbnail = new byte[] { 4, 5 };
        var document = new Document("sheet.pdf", Now, "notes", part.Id);
        db.Entry(document).Property(item => item.Id).CurrentValue = 17;
        document.SetBlob(new DocumentBlob(original, thumbnail, "application/pdf"));
        var picture = new Picture("photo.png", Now, "picture", part.Id);
        db.Entry(picture).Property(item => item.Id).CurrentValue = 17;
        picture.SetBlob(new PictureBlob([6, 7], [8], "image/png"));

        var snapshot = new StoredPartSnapshot(Guid.NewGuid(), part, [document], [picture], Now);
        original[0] = 99;
        thumbnail[0] = 99;
        part.Update("Changed", "other", "other", "other", Now.AddDays(1));
        document.UpdateName("changed.pdf");
        var retained = snapshot.Attachments.Single(item => item.Kind == "Document");
        var returned = retained.GetOriginalBytes();
        returned[0] = 42;

        Assert.Equal("Part", snapshot.Name);
        Assert.Equal("Description", snapshot.Description);
        Assert.Equal("sheet.pdf", retained.Name);
        Assert.Equal(new byte[] { 1, 2, 3 }, retained.GetOriginalBytes());
        Assert.Equal(new byte[] { 4, 5 }, retained.GetThumbnailBytes());
        Assert.Equal(new byte[] { 6, 7 }, snapshot.Attachments.Single(item => item.Kind == "Picture").GetOriginalBytes());
    }

    [Fact]
    public void GetContentToken_EquivalentContentAndReorderedAttachments_ReturnsSameToken()
    {
        using var db = CreateContext();
        var part = CreatePart(db);
        var first = new Document("a.pdf", Now, "", part.Id);
        var second = new Document("b.pdf", Now, "", part.Id);
        db.Entry(first).Property(item => item.Id).CurrentValue = 1;
        db.Entry(second).Property(item => item.Id).CurrentValue = 2;
        first.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        second.SetBlob(new DocumentBlob([3], [4], "application/pdf"));
        var one = new StoredPartSnapshot(Guid.NewGuid(), part, [first, second], [], Now);
        var two = new StoredPartSnapshot(Guid.NewGuid(), part, [second, first], [], Now.AddDays(1));

        Assert.Equal(one.GetContentToken(), two.GetContentToken());
        Assert.Matches("^v1:[0-9A-F]{64}$", one.GetContentToken());
        second.UpdateName("changed.pdf");
        var changed = new StoredPartSnapshot(Guid.NewGuid(), part, [first, second], [], Now);
        Assert.NotEqual(one.GetContentToken(), changed.GetContentToken());
        second.UpdateName("b.pdf");
        second.SetBlob(new DocumentBlob([3, 5], [4], "application/pdf"));
        var contentChanged = new StoredPartSnapshot(Guid.NewGuid(), part, [first, second], [], Now);
        Assert.NotEqual(one.GetContentToken(), contentChanged.GetContentToken());
    }

    [Fact]
    public void Capture_AttachmentContentNotLoaded_RejectsSnapshot()
    {
        using var db = CreateContext();
        var part = CreatePart(db);
        var document = new Document("sheet.pdf", Now, "", part.Id);
        db.Entry(document).Property(item => item.Id).CurrentValue = 1;

        Assert.Throws<ArgumentException>(() => new StoredPartSnapshot(Guid.NewGuid(), part, [document], [], Now));
    }

    [Fact]
    public void Capture_AttachmentBelongingToAnotherPart_RejectsSnapshot()
    {
        using var db = CreateContext();
        var part = CreatePart(db);
        var picture = new Picture("photo.png", Now, "", part.Id + 1);
        db.Entry(picture).Property(item => item.Id).CurrentValue = 1;
        picture.SetBlob(new PictureBlob([1], [2], "image/png"));

        Assert.Throws<ArgumentException>(() => new StoredPartSnapshot(Guid.NewGuid(), part, [], [picture], Now));
    }

    [Fact]
    public void Add_SnapshotWithAttachment_TracksFileContentForInsertion()
    {
        using var db = CreateContext();
        var part = CreatePart(db);
        var document = new Document("sheet.pdf", Now, "notes", part.Id);
        db.Entry(document).Property(item => item.Id).CurrentValue = 1;
        document.SetBlob(new DocumentBlob([1, 2], [3], "application/pdf"));
        var snapshot = new StoredPartSnapshot(Guid.NewGuid(), part, [document], [], Now);

        db.PartSubmissionSnapshots.Add(snapshot);

        var attachment = Assert.Single(db.ChangeTracker.Entries<StoredSnapshotAttachment>());
        Assert.Equal(EntityState.Added, attachment.State);
        Assert.Equal(new byte[] { 1, 2 }, attachment.Property<byte[]>("originalBytes").CurrentValue);
        Assert.Equal(new byte[] { 3 }, attachment.Property<byte[]>("thumbnailBytes").CurrentValue);
    }

    [Fact]
    public void MigrationScript_SnapshotSchema_RetainsFileCopiesAndRestrictsDeletes()
    {
        using var db = CreateContext();
        var sql = db.GetService<IMigrator>().GenerateScript("20261214120000_AddApprovalSequences", "20261214130000_AddPartSubmissionSnapshots");

        Assert.Contains("CREATE TABLE [PartSubmissionSnapshots]", sql);
        Assert.Contains("CREATE TABLE [PartSubmissionSnapshotAttachments]", sql);
        Assert.Contains("[OriginalBytes] varbinary(max) NOT NULL", sql);
        Assert.Contains("[ThumbnailBytes] varbinary(max) NOT NULL", sql);
        Assert.DoesNotContain("ON DELETE CASCADE", sql);
        var snapshot = db.Model.FindEntityType(typeof(StoredPartSnapshot))!;
        var foreignKey = Assert.Single(snapshot.GetForeignKeys());
        Assert.Equal(new[] { "Id", "PartId" }, foreignKey.Properties.Select(property => property.Name));
        Assert.Equal(DeleteBehavior.Restrict, foreignKey.DeleteBehavior);
    }

    private static ApplicationDbContext CreateContext() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlServer("Server=localhost;Database=OfflineOnly;Trusted_Connection=True;TrustServerCertificate=True").Options);

    private static ProductPart CreatePart(ApplicationDbContext db)
    {
        var part = new ProductPart("Part", "Description", "Manufacturer", "Designation", Now);
        db.Entry(part).Property(item => item.Id).CurrentValue = 3;
        return part;
    }
}
