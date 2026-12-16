using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;
using QualityPilot.Functions;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

[Collection("SQL approval workflow")]
public sealed class PartCorrectionCopyTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task PostAsync_DisabledOrInvalidCaller_RejectsBeforeDatabaseAccess()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer("Server=localhost;Database=unused;Integrated Security=true").Options;
        var service = new PartCorrectionCopyService(options, TimeProvider.System);
        var disabled = new PartCorrectionCopyHttp(service, new PartCorrectionWriteSetting(null, null));
        var request = Request("admin", "{}");
        Assert.IsType<NotFoundResult>(await disabled.PostAsync(request, 1, 2, Guid.NewGuid(), default));
        Assert.Equal("no-store", request.HttpContext.Response.Headers["Cache-Control"].ToString());
        var handler = new PartCorrectionCopyHttp(service, new PartCorrectionWriteSetting("true", "true"));
        Assert.IsType<NotFoundResult>(await disabled.CancelAsync(Request("admin", "{}"), 1, 2, Guid.NewGuid(), default));
        request.Headers.Remove(ClientPrincipal.HeaderName);
        Assert.IsType<UnauthorizedResult>(await handler.PostAsync(request, 1, 2, Guid.NewGuid(), default));
        var unauthenticated = Request("admin", "{}");
        unauthenticated.Headers.Remove(ClientPrincipal.HeaderName);
        Assert.IsType<UnauthorizedResult>(await handler.CancelAsync(unauthenticated, 1, 2, Guid.NewGuid(), default));
        Assert.Equal(403, Assert.IsType<ObjectResult>(await handler.PostAsync(Request("editor", "{}"), 1, 2, Guid.NewGuid(), default)).StatusCode);
        Assert.Equal(403, Assert.IsType<ObjectResult>(await handler.CancelAsync(Request("editor", "{}"), 1, 2, Guid.NewGuid(), default)).StatusCode);
        Assert.IsType<BadRequestObjectResult>(await handler.PostAsync(Request("admin", "{}"), 0, 2, Guid.NewGuid(), default));
        Assert.IsType<BadRequestObjectResult>(await handler.PostAsync(Request("admin", "{}"), 1, 2, Guid.Empty, default));
        Assert.IsType<BadRequestObjectResult>(await handler.CancelAsync(Request("admin", "{}"), 1, 2, Guid.Empty, default));
        var wrongMethod = Request("admin", "{}");
        wrongMethod.Method = "GET";
        Assert.Equal(405, Assert.IsType<StatusCodeResult>(await handler.CancelAsync(wrongMethod, 1, 2, Guid.NewGuid(), default)).StatusCode);
        foreach (var json in new[] { "{}", "null", "{invalid", ValidBody(false), ValidBody(true).Replace("\"reason\":\"Correct typo\"", "\"reason\":\"Correct typo\",\"unknown\":1") })
            Assert.IsType<BadRequestObjectResult>(await handler.PostAsync(Request("admin", json), 1, 2, Guid.NewGuid(), default));
    }

    [SqlApprovalWorkflowFact]
    public async Task CopyForProductAsync_ApprovedSharedPart_CopiesAttachmentsAndMovesOnlySelectedLinkOnce()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests require the dedicated local approval-lock database.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var selected = new Product("Selected product", "", "", "", DateTime.UtcNow);
        var remaining = new Product("Remaining product", "", "", "", DateTime.UtcNow);
        var source = new ProductPart("Before", "Old description", "Old maker", "Old type", DateTime.UtcNow);
        source.Products.Add(selected);
        source.Products.Add(remaining);
        db.ProductParts.Add(source);
        await db.SaveChangesAsync();
        var replacedDocument = new Document("old-sheet.pdf", DateTime.UtcNow, "replaced", source.Id, productId: selected.Id);
        replacedDocument.SetBlob(new DocumentBlob([10], [11], "application/pdf"));
        var replacedPicture = new Picture("old-photo.png", DateTime.UtcNow, "replaced", source.Id, productId: selected.Id);
        replacedPicture.SetBlob(new PictureBlob([12], [13], "image/png"));
        db.Documents.Add(replacedDocument);
        db.Pictures.Add(replacedPicture);
        await db.SaveChangesAsync();
        var sourceDocument = new Document("sheet.pdf", DateTime.UtcNow, "specification", source.Id,
            replaceDocumentId: replacedDocument.Id, productId: selected.Id);
        sourceDocument.SetBlob(new DocumentBlob([1, 2, 3], [4, 5], "application/pdf"));
        var sourcePicture = new Picture("photo.png", DateTime.UtcNow, "photo notes", source.Id,
            replacePictureId: replacedPicture.Id, productId: selected.Id);
        sourcePicture.SetBlob(new PictureBlob([6, 7], [8, 9], "image/png"));
        db.Documents.Add(sourceDocument);
        db.Pictures.Add(sourcePicture);
        await db.SaveChangesAsync();
        await db.Documents.Where(item => item.Id == replacedDocument.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ReplacedByDocumentId, sourceDocument.Id));
        await db.Pictures.Where(item => item.Id == replacedPicture.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ReplacedByPictureId, sourcePicture.Id));

        var actor = new ApprovalActor("admin-id", "aad", "Administrator");
        var reservationService = new PartUploadReservationService(options);
        var reservationId = Guid.NewGuid();
        Assert.False(await reservationService.ReserveAsync(source.Id, reservationId, "Document", actor, ["admin"], default));
        var handler = new PartCorrectionCopyHttp(new PartCorrectionCopyService(options, TimeProvider.System),
            new PartCorrectionWriteSetting("true", "true"));
        var unsubmittedBaseline = (await new PartCorrectionPreparationLookup(options, TimeProvider.System).GetAsync(source.Id, ["admin"], default))!;
        var uploadConflictBody = JsonSerializer.Serialize(new
        {
            details = unsubmittedBaseline.Details with { Name = "Corrected copy" },
            expectedContentToken = unsubmittedBaseline.ContentToken,
            expectedSubmissionId = unsubmittedBaseline.SubmissionId,
            expectedRowVersion = unsubmittedBaseline.RowVersion,
            expectedProductIds = unsubmittedBaseline.Products.Select(item => item.Id),
            reason = "Correct typo",
            acknowledgeUnreviewedDetails = true
        }, JsonOptions);
        Assert.IsType<ConflictObjectResult>(await handler.PostAsync(Request("admin", uploadConflictBody), source.Id, selected.Id, Guid.NewGuid(), default));
        Assert.True(await reservationService.CancelAsync(source.Id, reservationId, "Document", actor, ["admin"], default));

        var submission = await new PartSubmissionService(options, TimeProvider.System).SubmitAsync(source.Id,
            [new ApprovalStepDefinition("applied", "Applied", ["approver"], true)], actor, ["editor"], null, default);
        var draftService = new PartDraftService(options);
        await draftService.SaveAsync(source.Id, submission, null,
            new ProductPartDetails("Draft", "Draft details", "Maker", "Type", source.ApplicationDate), ["editor"], default);
        var pendingBaseline = (await new PartCorrectionPreparationLookup(options, TimeProvider.System).GetAsync(source.Id, ["admin"], default))!;
        var draftConflictBody = JsonSerializer.Serialize(new
        {
            details = pendingBaseline.Details with { Name = "Corrected copy" },
            expectedContentToken = pendingBaseline.ContentToken,
            expectedSubmissionId = pendingBaseline.SubmissionId,
            expectedRowVersion = pendingBaseline.RowVersion,
            expectedProductIds = pendingBaseline.Products.Select(item => item.Id),
            reason = "Correct typo",
            acknowledgeUnreviewedDetails = true
        }, JsonOptions);
        Assert.IsType<ConflictObjectResult>(await handler.PostAsync(Request("admin", draftConflictBody), source.Id, selected.Id, Guid.NewGuid(), default));
        Assert.Equal(1, await db.PartDrafts.Where(item => item.PartId == source.Id).ExecuteDeleteAsync());

        var sequence = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        await new ApprovalDecisionService(options, TimeProvider.System).DecideAsync(submission, sequence.RowVersion,
            "applied", "Ok", actor, ["approver"], null, default);
        var baseline = (await new PartCorrectionPreparationLookup(options, TimeProvider.System).GetAsync(source.Id, ["admin"], default))!;
        var currentRowVersion = baseline.RowVersion ?? throw new InvalidOperationException("The approved submission has no rowversion.");
        var body = JsonSerializer.Serialize(new
        {
            details = baseline.Details with { Name = "Corrected copy", Description = "New description" },
            expectedContentToken = baseline.ContentToken,
            expectedSubmissionId = baseline.SubmissionId,
            expectedRowVersion = currentRowVersion,
            expectedProductIds = baseline.Products.Select(item => item.Id),
            reason = "Correct typo",
            acknowledgeUnreviewedDetails = true
        }, JsonOptions);
        var staleRowVersionBody = JsonSerializer.Serialize(new
        {
            details = baseline.Details with { Name = "Corrected copy", Description = "New description" },
            expectedContentToken = baseline.ContentToken,
            expectedSubmissionId = baseline.SubmissionId,
            expectedRowVersion = GetDifferentRowVersion(currentRowVersion),
            expectedProductIds = baseline.Products.Select(item => item.Id),
            reason = "Correct typo",
            acknowledgeUnreviewedDetails = true
        }, JsonOptions);
        Assert.IsType<ConflictObjectResult>(await handler.PostAsync(Request("admin", staleRowVersionBody), source.Id, selected.Id, Guid.NewGuid(), default));
        var staleContentToken = baseline.ContentToken[..3] + (baseline.ContentToken[3] == 'A' ? 'B' : 'A') + baseline.ContentToken[4..];
        var staleBaseline = body.Replace(baseline.ContentToken, staleContentToken);
        Assert.IsType<ConflictObjectResult>(await handler.PostAsync(Request("admin", staleBaseline), source.Id, selected.Id, Guid.NewGuid(), default));
        var wrongScope = body.Replace("\"expectedProductIds\":[" + selected.Id + "," + remaining.Id + "]", "\"expectedProductIds\":[" + selected.Id + "]");
        Assert.IsType<ConflictObjectResult>(await handler.PostAsync(Request("admin", wrongScope), source.Id, selected.Id, Guid.NewGuid(), default));
        var changeRequests = new PartChangeRequestService(options, TimeProvider.System, new LockedPartChangeService(options, TimeProvider.System));
        var changeRequest = await changeRequests.CreateAsync(source.Id, "Review the updated details", actor, ["reader"], default);
        Assert.IsType<ConflictObjectResult>(await handler.PostAsync(Request("admin", body), source.Id, selected.Id, Guid.NewGuid(), default));
        await changeRequests.ReviewAsync(changeRequest.Id, false, "Declined for test", actor, ["approver"], default);
        var operation = Guid.NewGuid();
        var request = Request("admin", body, "admin-id");
        var concurrent = await Task.WhenAll(
            handler.PostAsync(request, source.Id, selected.Id, operation, default),
            handler.PostAsync(Request("admin", body, "admin-id"), source.Id, selected.Id, operation, default));
        Assert.All(concurrent, result => Assert.IsType<OkObjectResult>(result));
        Assert.Equal("no-store", request.HttpContext.Response.Headers["Cache-Control"].ToString());
        var resultJson = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(concurrent[0]).Value);
        var copyId = resultJson.GetProperty("partId").GetInt32();
        Assert.NotEqual(source.Id, copyId);
        Assert.Equal(copyId, JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(concurrent[1]).Value).GetProperty("partId").GetInt32());

        var sourceAfter = await db.ProductParts.AsNoTracking().Include(item => item.Products).SingleAsync(item => item.Id == source.Id);
        var copy = await db.ProductParts.AsNoTracking().Include(item => item.Products).SingleAsync(item => item.Id == copyId);
        Assert.Equal("Before", sourceAfter.Name);
        Assert.Equal(new[] { remaining.Id }, sourceAfter.Products.Select(item => item.Id));
        Assert.Equal(new[] { selected.Id }, copy.Products.Select(item => item.Id));
        Assert.Equal("Corrected copy", copy.Name);
        Assert.Equal("New description", copy.Description);

        var copiedDocument = await db.Documents.AsNoTracking().Include(item => item.Blob).SingleAsync(item => item.PartId == copyId);
        var copiedPicture = await db.Pictures.AsNoTracking().Include(item => item.Blob).SingleAsync(item => item.PartId == copyId);
        Assert.False(await db.Documents.AnyAsync(item => item.PartId == copyId && item.Name == replacedDocument.Name));
        Assert.False(await db.Pictures.AnyAsync(item => item.PartId == copyId && item.Name == replacedPicture.Name));
        Assert.NotEqual(sourceDocument.Id, copiedDocument.Id);
        Assert.Equal(sourceDocument.Name, copiedDocument.Name);
        Assert.Equal(selected.Id, copiedDocument.ProductId);
        Assert.Equal(sourceDocument.Blob!.OriginalBytes, copiedDocument.Blob!.OriginalBytes);
        Assert.Equal(sourceDocument.Blob.ThumbnailBytes, copiedDocument.Blob.ThumbnailBytes);
        Assert.NotEqual(sourcePicture.Id, copiedPicture.Id);
        Assert.Equal(sourcePicture.Blob!.OriginalBytes, copiedPicture.Blob!.OriginalBytes);
        Assert.Equal(sourcePicture.Blob.ThumbnailBytes, copiedPicture.Blob.ThumbnailBytes);
        Assert.False(await db.ApprovalSequences.AnyAsync(item => item.PartId == copyId));
        Assert.False(await db.PartSubmissionSnapshots.AnyAsync(item => item.PartId == copyId));
        var preserved = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submission);
        Assert.Equal("Ok", preserved.Restore().Steps.Single().Status);
        Assert.True(await db.PartSubmissionSnapshots.AnyAsync(item => item.Id == submission && item.PartId == source.Id));
        await Assert.ThrowsAsync<PartCorrectionConflictException>(() => new PartMetadataCorrectionService(options, TimeProvider.System)
            .CorrectAsync(operation, source.Id, baseline.Details, baseline.ContentToken, baseline.SubmissionId, baseline.RowVersion,
                baseline.Products.Select(item => item.Id).ToArray(), actor, ["admin"], "Correct typo", default));

        var audit = await db.PartCorrectionCopyOperations.AsNoTracking().SingleAsync(item => item.Id == operation);
        var auditPage = await new PartCorrectionCopyAuditLookup(options).ListAsync(source.Id, null, ["admin"], default);
        var displayedAudit = Assert.Single(auditPage.Items);
        Assert.Equal(operation, displayedAudit.Id);
        Assert.Equal(selected.Id, displayedAudit.ProductId);
        Assert.Equal(copyId, displayedAudit.CopyPartId);
        Assert.Equal("Before", displayedAudit.Before.Name);
        Assert.Equal("Corrected copy", displayedAudit.After.Name);
        Assert.Equal(new[] { selected.Id, remaining.Id }, displayedAudit.SourceProductIds);
        Assert.True(audit.AuditOrder > 0);
        Assert.Equal(source.Id, audit.SourcePartId);
        Assert.Equal(selected.Id, audit.ProductId);
        Assert.Equal(copyId, audit.CopyPartId);
        Assert.Equal("admin-id", audit.UserId);
        Assert.Equal("Correct typo", audit.Reason);
        Assert.Equal(baseline.ContentToken, audit.SourceContentToken);
        Assert.StartsWith("v1:", audit.CopyContentToken);
        Assert.Equal(new[] { selected.Id, remaining.Id }, JsonSerializer.Deserialize<int[]>(audit.SourceProductIdsJson));
        Assert.IsType<OkObjectResult>(await handler.PostAsync(Request("admin", body, "admin-id"), source.Id, selected.Id, operation, default));
        Assert.IsType<ConflictObjectResult>(await handler.PostAsync(Request("admin", body.Replace("Correct typo", "Other reason"), "admin-id"), source.Id, selected.Id, operation, default));
        Assert.IsType<ConflictObjectResult>(await handler.PostAsync(Request("admin", body, "different-admin"), source.Id, selected.Id, operation, default));
        var committedCancellation = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(
            await handler.CancelAsync(Request("admin", body, "admin-id"), source.Id, selected.Id, operation, default)).Value);
        Assert.Equal("committed", committedCancellation.GetProperty("status").GetString());
        Assert.Equal(copyId, committedCancellation.GetProperty("partId").GetInt32());
        Assert.IsType<ConflictObjectResult>(await handler.CancelAsync(Request("admin", body.Replace("Correct typo", "Other reason"), "admin-id"), source.Id, selected.Id, operation, default));
        Assert.IsType<ConflictObjectResult>(await handler.CancelAsync(Request("admin", body, "different-admin"), source.Id, selected.Id, operation, default));

        var fencedOperation = Guid.NewGuid();
        var cancelled = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(
            await handler.CancelAsync(Request("admin", body, "admin-id"), source.Id, selected.Id, fencedOperation, default)).Value);
        Assert.Equal("cancelled", cancelled.GetProperty("status").GetString());
        Assert.True(cancelled.GetProperty("partId").ValueKind == JsonValueKind.Null);
        var fencedReplay = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(
            await handler.PostAsync(Request("admin", body, "admin-id"), source.Id, selected.Id, fencedOperation, default)).Value);
        Assert.Equal("cancelled", fencedReplay.GetProperty("status").GetString());
        Assert.True(fencedReplay.GetProperty("partId").ValueKind == JsonValueKind.Null);
        await Assert.ThrowsAsync<PartCorrectionConflictException>(() => new PartMetadataCorrectionService(options, TimeProvider.System)
            .CorrectAsync(fencedOperation, source.Id, baseline.Details, baseline.ContentToken, baseline.SubmissionId, baseline.RowVersion,
                baseline.Products.Select(item => item.Id).ToArray(), actor, ["admin"], "Correct typo", default));
        Assert.Equal(1, await db.PartCorrectionCopyOperations.CountAsync(item => item.SourcePartId == source.Id));
        Assert.Equal(1, await db.PartCorrectionCancellations.CountAsync(item => item.Id == fencedOperation));
    }

    [SqlApprovalWorkflowFact]
    public async Task CopyCancellation_RacingCreation_PreservesOneDurableOutcome()
    {
        var connection = Environment.GetEnvironmentVariable("QUALITYPILOT_TEST_SQL_CONNECTION")!;
        var target = new SqlConnectionStringBuilder(connection);
        if (target.InitialCatalog != "QualityPilot_CopilotApprovalLock_20261214" ||
            !string.Equals(target.DataSource, "localhost", StringComparison.OrdinalIgnoreCase) || !target.IntegratedSecurity)
            throw new InvalidOperationException("SQL integration tests require the dedicated local approval-lock database.");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(connection).Options;
        await using var db = new ApplicationDbContext(options);
        await db.Database.MigrateAsync();
        var handler = new PartCorrectionCopyHttp(new PartCorrectionCopyService(options, TimeProvider.System),
            new PartCorrectionWriteSetting("true", "true"));

        for (var iteration = 0; iteration < 3; iteration++)
        {
            var selected = new Product($"Selected {Guid.NewGuid():N}", "", "", "", DateTime.UtcNow);
            var remaining = new Product($"Remaining {Guid.NewGuid():N}", "", "", "", DateTime.UtcNow);
            var source = new ProductPart("Before", "Old", "Maker", "Type", DateTime.UtcNow);
            source.Products.Add(selected);
            source.Products.Add(remaining);
            db.ProductParts.Add(source);
            await db.SaveChangesAsync();
            var baseline = (await new PartCorrectionPreparationLookup(options, TimeProvider.System)
                .GetAsync(source.Id, ["admin"], default))!;
            var body = JsonSerializer.Serialize(new
            {
                details = baseline.Details with { Name = "After" },
                expectedContentToken = baseline.ContentToken,
                expectedSubmissionId = baseline.SubmissionId,
                expectedRowVersion = baseline.RowVersion,
                expectedProductIds = baseline.Products.Select(item => item.Id),
                reason = "Typo",
                acknowledgeUnreviewedDetails = true
            }, JsonOptions);
            var operationId = Guid.NewGuid();
            var results = await Task.WhenAll(
                handler.CancelAsync(Request("admin", body, "copy-admin"), source.Id, selected.Id, operationId, default),
                handler.PostAsync(Request("admin", body, "copy-admin"), source.Id, selected.Id, operationId, default));
            var cancellation = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(results[0]).Value);
            var creation = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(results[1]).Value);
            var status = cancellation.GetProperty("status").GetString();
            Assert.Contains(status, new[] { "cancelled", "committed" });
            Assert.Equal(source.Id, cancellation.GetProperty("sourcePartId").GetInt32());
            Assert.Equal(selected.Id, cancellation.GetProperty("productId").GetInt32());
            Assert.Equal(operationId, cancellation.GetProperty("operationId").GetGuid());
            if (status == "cancelled")
            {
                Assert.True(cancellation.GetProperty("partId").ValueKind == JsonValueKind.Null);
                Assert.Equal("cancelled", creation.GetProperty("status").GetString());
                Assert.True(creation.GetProperty("partId").ValueKind == JsonValueKind.Null);
                Assert.False(await db.PartCorrectionCopyOperations.AnyAsync(item => item.Id == operationId));
                Assert.True(await db.PartCorrectionCancellations.AnyAsync(item => item.Id == operationId));
            }
            else
            {
                var copyId = cancellation.GetProperty("partId").GetInt32();
                Assert.Equal(copyId, creation.GetProperty("partId").GetInt32());
                Assert.False(creation.TryGetProperty("status", out _));
                Assert.True(await db.PartCorrectionCopyOperations.AnyAsync(item => item.Id == operationId));
                Assert.False(await db.PartCorrectionCancellations.AnyAsync(item => item.Id == operationId));
                var copy = await db.ProductParts.AsNoTracking().Include(item => item.Products).SingleAsync(item => item.Id == copyId);
                Assert.Equal(new[] { selected.Id }, copy.Products.Select(item => item.Id));
            }

            var repeat = JsonSerializer.SerializeToElement(Assert.IsType<OkObjectResult>(
                await handler.CancelAsync(Request("admin", body, "copy-admin"), source.Id, selected.Id, operationId, default)).Value);
            Assert.Equal(status, repeat.GetProperty("status").GetString());
            Assert.IsType<ConflictObjectResult>(await handler.CancelAsync(
                Request("admin", body.Replace("Typo", "Different"), "copy-admin"), source.Id, selected.Id, operationId, default));
            Assert.IsType<ConflictObjectResult>(await handler.CancelAsync(
                Request("admin", body, "different-admin"), source.Id, selected.Id, operationId, default));
        }
    }

    private static byte[] GetDifferentRowVersion(byte[] rowVersion)
    {
        var result = rowVersion.ToArray();
        result[0] ^= byte.MaxValue;
        return result;
    }

    private static string ValidBody(bool acknowledge) => JsonSerializer.Serialize(new
    {
        details = new { name = "New", description = "", manufacturer = "", designation = "", applicationDate = DateTime.UtcNow },
        expectedContentToken = "v1:" + new string('A', 64), expectedSubmissionId = (Guid?)null,
        expectedRowVersion = (byte[]?)null, expectedProductIds = new[] { 7 }, reason = "Correct typo", acknowledgeUnreviewedDetails = acknowledge
    }, JsonOptions);

    private static HttpRequest Request(string role, string body, string userId = "user")
    {
        var request = new DefaultHttpContext().Request;
        request.Method = "POST";
        request.ContentType = "application/json";
        request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        var json = JsonSerializer.Serialize(new { userId, identityProvider = "aad", userDetails = "User", userRoles = new[] { role } });
        request.Headers[ClientPrincipal.HeaderName] = Convert.ToBase64String(Encoding.UTF8.GetBytes(json));
        return request;
    }
}
