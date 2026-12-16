using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Domain.Entities;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class LegacyAttachmentProtectionServiceTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("false", false)]
    [InlineData("TRUE", true)]
    public void Protection_ValidSetting_UsesConfiguredValue(string? setting, bool expected) =>
        Assert.Equal(expected, new LegacyAttachmentProtection(setting).IsEnabled);

    [Theory]
    [InlineData("")]
    [InlineData("yes")]
    public void Protection_InvalidSetting_Throws(string setting) =>
        Assert.Throws<InvalidOperationException>(() => new LegacyAttachmentProtection(setting));

    [SqlApprovalWorkflowFact]
    public async Task AttachmentMutations_UnsubmittedAndSubmittedParts_FollowsPartLock()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (!string.Equals(target.InitialCatalog, "QualityPilot_CopilotApprovalLock_20261214", StringComparison.Ordinal) ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests may only use the dedicated localhost approval-lock database with integrated authentication.");

        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var part = new ProductPart("Unsubmitted", "", "", "", DateTime.UtcNow);
        var submittedPart = new ProductPart("Submitted", "", "", "", DateTime.UtcNow);
        db.ProductParts.AddRange(part, submittedPart);
        await db.SaveChangesAsync();
        var service = new LegacyAttachmentProtectionService(options, new LegacyAttachmentProtection("true"));

        var standaloneDocument = new Document("standalone.pdf", DateTime.UtcNow, "", null);
        standaloneDocument.SetBlob(new DocumentBlob([1], [2], "application/pdf"));
        Assert.Equal(LegacyAttachmentResult.Completed, await service.CreateDocumentAsync(standaloneDocument, default));

        var partDocument = new Document("part.pdf", DateTime.UtcNow, "", part.Id);
        partDocument.SetBlob(new DocumentBlob([3], [4], "application/pdf"));
        Assert.Equal(LegacyAttachmentResult.Completed, await service.CreateDocumentAsync(partDocument, default));
        await using (var read = new ApplicationDbContext(options))
        {
            Assert.Equal("part.pdf", (await read.Documents.AsNoTracking().SingleAsync(item => item.Id == partDocument.Id)).Name);
        }

        Assert.Equal(LegacyAttachmentResult.Completed, await service.UpdateDocumentAsync(partDocument.Id,
            "edited.pdf", "edited", part.Id, null, null, default));
        await using (var verify = new ApplicationDbContext(options))
        {
            var edited = await verify.Documents.AsNoTracking().SingleAsync(item => item.Id == partDocument.Id);
            Assert.Equal("edited.pdf", edited.Name);
            Assert.Null(edited.PartId);
        }

        var submittedDocument = new Document("submitted.pdf", DateTime.UtcNow, "", submittedPart.Id);
        submittedDocument.SetBlob(new DocumentBlob([5], [6], "application/pdf"));
        Assert.Equal(LegacyAttachmentResult.Completed, await service.CreateDocumentAsync(submittedDocument, default));

        var actor = new ApprovalActor("tester", "test", "Tester");
        var steps = new[] { new ApprovalStepDefinition("applied", "Applied", ["approver"], true) };
        var submission = await new PartSubmissionService(options, TimeProvider.System)
            .SubmitAsync(submittedPart.Id, steps, actor, ["editor"], null, default);

        Assert.False(await db.Documents.AnyAsync(item => item.Name == "created-after-submission.pdf"));

        Assert.Equal(LegacyAttachmentResult.Submitted, await service.UpdateDocumentAsync(standaloneDocument.Id,
            "standalone-edited.pdf", "edited", null, submittedPart.Id, null, default));
        Assert.Equal(LegacyAttachmentResult.Submitted, await service.UpdateDocumentAsync(standaloneDocument.Id,
            "forbidden.pdf", "edited", null, submittedPart.Id, null, default));

        var picture = new Picture("picture.png", DateTime.UtcNow, "", submittedPart.Id);
        picture.SetBlob(new PictureBlob([7], [8], "image/png"));
        Assert.Equal(LegacyAttachmentResult.Submitted, await service.CreatePictureAsync(picture, default));
        Assert.False(await db.Pictures.AnyAsync(item => item.Name == "picture.png"));

        await using var final = new ApplicationDbContext(options);
        var sequence = await final.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        await new ApprovalDecisionService(options, TimeProvider.System)
            .DecideAsync(submission, sequence.RowVersion, "applied", "Ok", actor, ["approver"], null, default);
        var approvedPicture = new Picture("approved-picture.png", DateTime.UtcNow, "", submittedPart.Id);
        approvedPicture.SetBlob(new PictureBlob([7], [8], "image/png"));
        Assert.Equal(LegacyAttachmentResult.Submitted, await service.CreatePictureAsync(approvedPicture, default));
        Assert.False(await final.Pictures.AsNoTracking().AnyAsync(item => item.Name == "approved-picture.png"));
        Assert.Null((await final.Documents.AsNoTracking().SingleAsync(item => item.Id == standaloneDocument.Id)).PartId);

        Assert.Equal(LegacyAttachmentResult.Submitted, await service.UpdateDocumentAsync(submittedDocument.Id,
            "edited-submitted.pdf", "edited", submittedPart.Id, null, null, default));
        Assert.Equal(LegacyAttachmentResult.Submitted, await service.DeleteDocumentAsync(submittedDocument.Id, submittedPart.Id, default));
        Assert.True(await final.Documents.AnyAsync(item => item.Id == submittedDocument.Id));

        Assert.Equal(LegacyAttachmentResult.Completed, await service.DeleteDocumentAsync(standaloneDocument.Id, null, default));
        Assert.False(await final.Documents.AnyAsync(item => item.Id == standaloneDocument.Id));
        Assert.Equal(LegacyAttachmentResult.Completed, await service.DeleteDocumentAsync(partDocument.Id, null, default));
        Assert.False(await final.Documents.AnyAsync(item => item.Id == partDocument.Id));

        var disabled = new LegacyAttachmentProtectionService(options, new LegacyAttachmentProtection(null));
        var disabledPicture = new Picture("disabled.png", DateTime.UtcNow, "", submittedPart.Id);
        disabledPicture.SetBlob(new PictureBlob([9], [10], "image/png"));
        Assert.Equal(LegacyAttachmentResult.Completed, await disabled.CreatePictureAsync(disabledPicture, default));
        Assert.True(await final.Pictures.AnyAsync(item => item.Id == disabledPicture.Id));
    }
}
