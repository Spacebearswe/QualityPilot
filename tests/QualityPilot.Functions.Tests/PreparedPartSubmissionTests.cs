using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public class PreparedPartSubmissionTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
    private static readonly ApprovalActor Actor = new("user-1", "aad", "Alice");

    [Fact]
    public void AddTo_ValidSubmission_TracksSequenceSnapshotFileAndAuditTogether()
    {
        using var db = CreateContext();
        var part = CreatePart(db);
        var document = new Document("sheet.pdf", Now, "notes", part.Id);
        db.Entry(document).Property(item => item.Id).CurrentValue = 9;
        document.SetBlob(new DocumentBlob([1, 2], [3], "application/pdf"));
        var id = Guid.NewGuid();
        var submission = new PreparedPartSubmission(id, part, [document], [], Steps(), Actor, Now, "Updated");

        submission.AddTo(db);

        Assert.Equal(EntityState.Added, db.Entry(submission.Sequence).State);
        Assert.Equal(EntityState.Added, db.Entry(submission.Snapshot).State);
        Assert.Equal(EntityState.Added, db.Entry(submission.Audit).State);
        var attachment = Assert.Single(db.ChangeTracker.Entries<StoredSnapshotAttachment>());
        Assert.Equal(EntityState.Added, attachment.State);
        Assert.Equal(id, submission.Sequence.Id);
        Assert.Equal(id, submission.Snapshot.Id);
        Assert.Equal(id, submission.Audit.SubmissionId);
        Assert.Equal(part.Id, submission.Audit.PartId);
        Assert.Equal("user-1", submission.Audit.UserId);
        Assert.Equal("aad", submission.Audit.IdentityProvider);
        Assert.Equal("Alice", submission.Audit.UserDetails);
        Assert.Equal("Updated", submission.Audit.Reason);
        Assert.Equal(Now, submission.Audit.OccurredAt);
        Assert.All(submission.Sequence.Restore().Steps, step => Assert.Equal("Pending", step.Status));
    }

    [Fact]
    public void Constructor_InvalidActor_RejectsSubmissionWithoutTrackingRecords()
    {
        using var db = CreateContext();
        var part = CreatePart(db);

        Assert.Throws<ArgumentException>(() => new PreparedPartSubmission(Guid.NewGuid(), part, [], [], Steps(), new ApprovalActor("", "aad", "Alice"), Now, null));
        Assert.Empty(db.ChangeTracker.Entries<PartSubmissionAudit>());
        Assert.Empty(db.ChangeTracker.Entries<StoredPartSnapshot>());
        Assert.Empty(db.ChangeTracker.Entries<StoredApprovalSequence>());
    }

    [Fact]
    public void Constructor_MissingAttachmentContent_RejectsSubmission()
    {
        using var db = CreateContext();
        var part = CreatePart(db);
        var document = new Document("sheet.pdf", Now, "", part.Id);
        db.Entry(document).Property(item => item.Id).CurrentValue = 9;

        Assert.Throws<ArgumentException>(() => new PreparedPartSubmission(Guid.NewGuid(), part, [document], [], Steps(), Actor, Now, null));
        Assert.Empty(db.ChangeTracker.Entries<PartSubmissionAudit>());
        Assert.Empty(db.ChangeTracker.Entries<StoredApprovalSequence>());
    }

    [Fact]
    public void MigrationScript_SubmissionAudit_StoresIdentityAndRestrictsDeletion()
    {
        using var db = CreateContext();
        var sql = db.GetService<IMigrator>().GenerateScript("20261214130000_AddPartSubmissionSnapshots", "20261214140000_AddPartSubmissionAudits");

        Assert.Contains("CREATE TABLE [PartSubmissionAudits]", sql);
        Assert.Contains("[UserId] nvarchar(200) NOT NULL", sql);
        Assert.Contains("[Reason] nvarchar(2000) NULL", sql);
        Assert.DoesNotContain("ON DELETE CASCADE", sql);
        var foreignKey = Assert.Single(db.Model.FindEntityType(typeof(PartSubmissionAudit))!.GetForeignKeys());
        Assert.Equal(new[] { "SubmissionId", "PartId" }, foreignKey.Properties.Select(property => property.Name));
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

    private static ApprovalStepDefinition[] Steps() =>
    [
        new("applied", "Applied", ["approver", "admin"], true),
        new("technical", "Technical", ["approver", "admin"], false),
        new("environmental", "Environmental", ["approver", "admin"], false)
    ];
}
