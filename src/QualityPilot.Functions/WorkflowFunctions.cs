using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Api.Services;
using QualityPilot.Application.Approvals;
using QualityPilot.Application.ProductParts;
using QualityPilot.Domain.Entities;
using QualityPilot.Functions.Security;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions;

/// <summary>Manages submitted approval workflows through the managed Functions API.</summary>
public sealed class WorkflowFunctions(
    ApplicationDbContext db,
    PartSubmissionService submissions,
    CurrentPartSubmissionLookup currentSubmissions,
    PartContentTokenLookup contentTokens,
    WorkflowAuditLookup auditLookup,
    PartUploadReservationLookup uploadReservations,
    UploadReservationHttp uploadReservationHttp,
    UploadReservationListHttp uploadReservationListHttp,
    ReservedUploadHttp reservedUploadHttp,
    ApprovalDecisionService decisions,
    PartDraftService drafts,
    PartDraftSubmissionService draftSubmissions,
    LockedPartChangeService lockedChanges,
    PartChangeRequestService changeRequests,
    PartUsabilityService usability,
    IPictureDataProcessor pictureProcessor,
    IDocumentDataProcessor documentProcessor)
{
    private static readonly ApprovalStepDefinition[] PilotSteps =
    [
        new("applied", "Applied", ["approver", "admin"], true),
        new("technical", "Technical", ["approver", "admin"], false),
        new("environmental", "Environmental", ["approver", "admin"], false)
    ];

    /// <summary>Returns a current or historical submission state and concurrency token.</summary>
    [Function("WorkflowSubmission")]
    public async Task<IActionResult> SubmissionAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "workflow/submissions/{submissionId:guid}")] HttpRequest request,
        Guid submissionId, CancellationToken cancellationToken)
    {
        var stored = await db.ApprovalSequences.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == submissionId, cancellationToken);
        if (stored is null)
            return new NotFoundResult();
        return new OkObjectResult(ToSubmissionDto(stored));
    }

    /// <summary>Returns a saved part's current submission, or null when it has not been submitted.</summary>
    [Function("WorkflowCurrentPartSubmission")]
    public async Task<IActionResult> CurrentPartSubmissionAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "workflow/parts/{partId:int}/submission")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        var result = await currentSubmissions.GetAsync(partId, cancellationToken);
        if (result is null)
            return new NotFoundResult();
        return new OkObjectResult(new WorkflowCurrentPartSubmissionDto(result.PartId,
            result.Submission is null ? null : ToSubmissionDto(result.Submission)));
    }

    /// <summary>Returns a point-in-time token for the saved part and its attachments.</summary>
    [Function("WorkflowPartContentToken")]
    public async Task<IActionResult> PartContentTokenAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "workflow/parts/{partId:int}/content-token")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        if (partId <= 0) return new BadRequestObjectResult(new { message = "A positive part identifier is required." });
        var token = await contentTokens.GetAsync(partId, cancellationToken);
        return token is null ? new NotFoundResult() : new OkObjectResult(new { partId, contentToken = token });
    }

    /// <summary>Lists a bounded page of the authenticated owner's upload reservations.</summary>
    [Function("WorkflowUploadReservationList")]
    public Task<IActionResult> UploadReservationListAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "workflow/parts/{partId:int}/upload-reservations")] HttpRequest request,
        int partId, CancellationToken cancellationToken) => uploadReservationListHttp.ListAsync(request, partId, cancellationToken);

    /// <summary>Returns the authenticated owner's point-in-time upload reservation status.</summary>
    [Function("WorkflowUploadReservationStatus")]
    public async Task<IActionResult> UploadReservationStatusAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "workflow/parts/{partId:int}/upload-reservations/{reservationId:guid}")] HttpRequest request,
        int partId, Guid reservationId, CancellationToken cancellationToken)
    {
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        var principal = ParsePrincipal(request);
        if (principal is null) return new UnauthorizedResult();
        try
        {
            var actor = new ApprovalActor(principal.UserId!, principal.IdentityProvider!, principal.UserDetails!);
            var result = await uploadReservations.GetAsync(partId, reservationId, actor, principal.Roles, cancellationToken);
            return result is null ? new NotFoundResult() : new OkObjectResult(result);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Reserves or cancels an upload identifier for the authenticated owner.</summary>
    [Function("WorkflowUploadReservationChange")]
    public Task<IActionResult> UploadReservationChangeAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", "delete", Route = "workflow/parts/{partId:int}/upload-reservations/{reservationId:guid}/{kind}")] HttpRequest request,
        int partId, Guid reservationId, string kind, CancellationToken cancellationToken) =>
        uploadReservationHttp.ChangeAsync(request, partId, reservationId, kind, cancellationToken);

    /// <summary>Completes a reserved part attachment upload.</summary>
    [Function("WorkflowReservedUploadCompletion")]
    public Task<IActionResult> ReservedUploadCompletionAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "workflow/parts/{partId:int}/upload-reservations/{reservationId:guid}/{kind}/complete")] HttpRequest request,
        int partId, Guid reservationId, string kind, CancellationToken cancellationToken) =>
        reservedUploadHttp.CompleteAsync(request, partId, reservationId, kind, cancellationToken);

    /// <summary>Returns retained workflow submission and decision history for a part.</summary>
    [Function("WorkflowPartAudit")]
    public async Task<IActionResult> PartAuditAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "workflow/parts/{partId:int}/audit")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        var entries = await auditLookup.GetAsync(partId, cancellationToken);
        return entries is null ? new NotFoundResult() : new OkObjectResult(entries);
    }

    /// <summary>Creates the first submitted approval sequence for a part.</summary>
    [Function("WorkflowSubmit")]
    public async Task<IActionResult> SubmitAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "workflow/parts/{partId:int}/submit")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        WorkflowSubmitRequest? input;
        try
        {
            input = await request.ReadFromJsonAsync<WorkflowSubmitRequest>(cancellationToken);
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid workflow submission JSON." });
        }
        catch (BadHttpRequestException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        if (input is null)
            return new BadRequestObjectResult(new { message = "A workflow submission is required." });
        try
        {
            var actor = new ApprovalActor(principal.UserId!, principal.IdentityProvider!, principal.UserDetails!);
            var submissionId = await submissions.SubmitAsync(partId, PilotSteps, actor, principal.Roles, input.Reason, cancellationToken, input.RequestId, input.ExpectedContentToken);
            var stored = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submissionId, cancellationToken);
            var sequence = stored.Restore();
            return new CreatedResult($"/api/workflow/submissions/{submissionId}",
                new WorkflowSubmissionDto(submissionId, partId, stored.IsCurrent, Convert.ToBase64String(stored.RowVersion),
                    sequence.IsPartLocked, sequence.IsUsable, sequence.Steps.Select(step =>
                        new WorkflowStepDto(step.Definition.Key, step.Definition.Name, step.Definition.ReviewerRoles.ToArray(),
                            step.Definition.LocksPartWhenApproved, step.Status)).ToArray()));
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return new NotFoundObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Records an ordinary approval decision for a submitted sequence.</summary>
    [Function("WorkflowDecide")]
    public async Task<IActionResult> DecideAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "workflow/submissions/{submissionId:guid}/decide")] HttpRequest request,
        Guid submissionId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            var input = await request.ReadFromJsonAsync<WorkflowDecisionRequest>(cancellationToken)
                ?? throw new ArgumentException("A workflow decision is required.");
            var rowVersion = DecodeRowVersion(input.RowVersion);
            var changed = await decisions.DecideAsync(submissionId, rowVersion, input.StepKey, input.Status,
                new ApprovalActor(principal.UserId!, principal.IdentityProvider!, principal.UserDetails!), principal.Roles,
                input.Reason, cancellationToken);
            return await DecisionResultAsync(submissionId, changed, cancellationToken);
        }
        catch (FormatException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (KeyNotFoundException ex)
        {
            return new NotFoundObjectResult(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Records an administrator correction for one approval status.</summary>
    [Function("WorkflowCorrection")]
    public async Task<IActionResult> CorrectionAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "workflow/submissions/{submissionId:guid}/correction")] HttpRequest request,
        Guid submissionId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            var input = await request.ReadFromJsonAsync<WorkflowDecisionRequest>(cancellationToken)
                ?? throw new ArgumentException("A workflow correction is required.");
            var rowVersion = DecodeRowVersion(input.RowVersion);
            var changed = await decisions.CorrectAsync(submissionId, rowVersion, input.StepKey, input.Status,
                new ApprovalActor(principal.UserId!, principal.IdentityProvider!, principal.UserDetails!), principal.Roles,
                input.Reason, cancellationToken);
            return await DecisionResultAsync(submissionId, changed, cancellationToken);
        }
        catch (FormatException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (KeyNotFoundException ex)
        {
            return new NotFoundObjectResult(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Reads the separate draft and its unchanged submitted baseline.</summary>
    [Function("WorkflowDraft")]
    public async Task<IActionResult> DraftAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "workflow/parts/{partId:int}/draft")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            var draft = await drafts.GetAsync(partId, principal.Roles, cancellationToken);
            if (draft is null)
                return new NotFoundResult();
            return new OkObjectResult(ToDraftDto(draft));
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Creates or updates the separate draft metadata.</summary>
    [Function("WorkflowDraftSave")]
    public async Task<IActionResult> DraftSaveAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "workflow/parts/{partId:int}/draft")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            var input = await request.ReadFromJsonAsync<WorkflowDraftSaveRequest>(cancellationToken)
                ?? throw new ArgumentException("A draft is required.");
            var draftVersion = input.DraftRowVersion is null ? null : DecodeRowVersion(input.DraftRowVersion);
            var version = await drafts.SaveAsync(partId, input.SubmissionId, draftVersion, input.Details,
                principal.Roles, cancellationToken);
            var draft = await drafts.GetAsync(partId, principal.Roles, cancellationToken);
            if (draft is null)
                return new NotFoundResult();
            return new OkObjectResult(ToDraftDto(draft));
        }
        catch (FormatException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (JsonException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (BadHttpRequestException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Validates an original file, generates its thumbnail, and adds it to a draft.</summary>
    [Function("WorkflowDraftAttachmentAdd")]
    public async Task<IActionResult> DraftAttachmentAddAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "workflow/parts/{partId:int}/draft/attachments")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            var input = await DraftAttachmentInput.ReadAsync<DraftAttachmentAddInput>(request, cancellationToken);
            var rowVersion = DecodeRowVersion(input.DraftRowVersion);
            var processed = DraftAttachmentInput.Process(input.Kind, input.ContentType, input.OriginalBase64,
                pictureProcessor, documentProcessor);
            var attachment = new StoredDraftAttachment(Guid.NewGuid(), input.Kind, input.Name, input.Notes,
                processed.ContentType, processed.OriginalBytes, processed.ThumbnailBytes);
            await drafts.AddAttachmentAsync(partId, input.SubmissionId,
                rowVersion, attachment, principal.Roles, cancellationToken);
            return await DraftMutationResultAsync(partId, principal.Roles, cancellationToken);
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid draft attachment JSON." });
        }
        catch (BadHttpRequestException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = ex.StatusCode };
        }
        catch (FormatException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Updates draft attachment metadata or replaces content after server-side processing.</summary>
    [Function("WorkflowDraftAttachmentUpdate")]
    public async Task<IActionResult> DraftAttachmentUpdateAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "workflow/parts/{partId:int}/draft/attachments/{attachmentId:guid}/{operation}")] HttpRequest request,
        int partId, Guid attachmentId, string operation, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            byte[] version;
            if (operation == "metadata")
            {
                var input = await request.ReadFromJsonAsync<WorkflowDraftAttachmentMetadataRequest>(cancellationToken)
                    ?? throw new ArgumentException("Draft attachment metadata is required.");
                version = await drafts.UpdateAttachmentMetadataAsync(partId, input.SubmissionId,
                    DecodeRowVersion(input.DraftRowVersion), attachmentId, input.Name, input.Notes,
                    principal.Roles, cancellationToken);
            }
            else if (operation == "content")
            {
                var input = await DraftAttachmentInput.ReadAsync<DraftAttachmentContentInput>(request, cancellationToken);
                var rowVersion = DecodeRowVersion(input.DraftRowVersion);
                var processed = DraftAttachmentInput.Process(input.Kind, input.ContentType, input.OriginalBase64,
                    pictureProcessor, documentProcessor);
                version = await drafts.ReplaceAttachmentContentAsync(partId, input.SubmissionId,
                    rowVersion, attachmentId, input.Kind, processed.ContentType,
                    processed.OriginalBytes, processed.ThumbnailBytes, principal.Roles, cancellationToken);
            }
            else
                return new BadRequestObjectResult(new { message = "The draft attachment operation must be metadata or content." });
            return await DraftMutationResultAsync(partId, principal.Roles, cancellationToken);
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid draft attachment JSON." });
        }
        catch (BadHttpRequestException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = ex.StatusCode };
        }
        catch (FormatException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Removes an attachment addition or changes a baseline exclusion marker.</summary>
    [Function("WorkflowDraftAttachmentMutation")]
    public async Task<IActionResult> DraftAttachmentMutationAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "delete", "put", Route = "workflow/parts/{partId:int}/draft/attachments/{attachmentId:guid}")] HttpRequest request,
        int partId, Guid attachmentId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            if (HttpMethods.IsDelete(request.Method))
            {
                var input = await request.ReadFromJsonAsync<WorkflowDraftRemoveRequest>(cancellationToken)
                    ?? throw new ArgumentException("A draft attachment removal is required.");
                await drafts.RemoveAttachmentAsync(partId, input.SubmissionId,
                    DecodeRowVersion(input.DraftRowVersion), attachmentId, principal.Roles, cancellationToken);
            }
            else
                return new BadRequestObjectResult(new { message = "Use the baseline exclusion route for submitted attachments." });
            return await DraftMutationResultAsync(partId, principal.Roles, cancellationToken);
        }
        catch (FormatException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Marks a submitted baseline attachment as excluded or retained in a draft.</summary>
    [Function("WorkflowDraftBaselineMutation")]
    public async Task<IActionResult> DraftBaselineMutationAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "put", Route = "workflow/parts/{partId:int}/draft/baseline/{kind}/{sourceId:int}")] HttpRequest request,
        int partId, string kind, int sourceId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            var input = await request.ReadFromJsonAsync<WorkflowDraftBaselineRequest>(cancellationToken)
                ?? throw new ArgumentException("A baseline attachment state is required.");
            await drafts.SetBaselineAttachmentRemovedAsync(partId, input.SubmissionId,
                DecodeRowVersion(input.DraftRowVersion), kind, sourceId, input.Removed,
                principal.Roles, cancellationToken);
            return await DraftMutationResultAsync(partId, principal.Roles, cancellationToken);
        }
        catch (FormatException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return new NotFoundObjectResult(new { message = ex.Message });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Atomically submits an unlocked draft as a new approval sequence.</summary>
    [Function("WorkflowDraftSubmit")]
    public async Task<IActionResult> DraftSubmitAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "workflow/parts/{partId:int}/draft/submit")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            var input = await request.ReadFromJsonAsync<WorkflowDraftSubmitRequest>(cancellationToken)
                ?? throw new ArgumentException("A draft submission is required.");
            var actor = new ApprovalActor(principal.UserId!, principal.IdentityProvider!, principal.UserDetails!);
            var successorId = await draftSubmissions.SubmitAsync(partId, input.SubmissionId,
                DecodeRowVersion(input.SequenceRowVersion), DecodeRowVersion(input.DraftRowVersion),
                PilotSteps, actor, principal.Roles, input.Reason, cancellationToken);
            var stored = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == successorId, cancellationToken);
            var sequence = stored.Restore();
            return new CreatedResult($"/api/workflow/submissions/{successorId}",
                new WorkflowSubmissionDto(successorId, partId, stored.IsCurrent, Convert.ToBase64String(stored.RowVersion),
                    sequence.IsPartLocked, sequence.IsUsable, sequence.Steps.Select(step =>
                        new WorkflowStepDto(step.Definition.Key, step.Definition.Name, step.Definition.ReviewerRoles.ToArray(),
                            step.Definition.LocksPartWhenApproved, step.Status)).ToArray()));
        }
        catch (FormatException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (JsonException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Changes a locked part as an administrator and creates a pending successor.</summary>
    [Function("WorkflowLockedChange")]
    public async Task<IActionResult> LockedChangeAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "workflow/parts/{partId:int}/locked-change")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            var input = await request.ReadFromJsonAsync<WorkflowLockedChangeRequest>(cancellationToken)
                ?? throw new ArgumentException("A locked-part change is required.");
            var actor = new ApprovalActor(principal.UserId!, principal.IdentityProvider!, principal.UserDetails!);
            var successor = await lockedChanges.ChangeAsync(partId, input.SubmissionId,
                DecodeRowVersion(input.RowVersion), input.Details, actor, principal.Roles, input.Reason,
                cancellationToken);
            if (successor is null)
                return new OkObjectResult(new { Changed = false });
            var stored = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == successor, cancellationToken);
            var sequence = stored.Restore();
            return new CreatedResult($"/api/workflow/submissions/{successor}",
                new WorkflowSubmissionDto(successor.Value, partId, stored.IsCurrent, Convert.ToBase64String(stored.RowVersion),
                    sequence.IsPartLocked, sequence.IsUsable, sequence.Steps.Select(step =>
                        new WorkflowStepDto(step.Definition.Key, step.Definition.Name, step.Definition.ReviewerRoles.ToArray(),
                            step.Definition.LocksPartWhenApproved, step.Status)).ToArray()));
        }
        catch (FormatException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (KeyNotFoundException ex)
        {
            return new NotFoundObjectResult(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Creates or lists change requests for a part.</summary>
    [Function("WorkflowChangeRequests")]
    public async Task<IActionResult> ChangeRequestsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", Route = "workflow/parts/{partId:int}/change-requests")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        if (HttpMethods.IsGet(request.Method))
        {
            var requests = await changeRequests.GetForPartAsync(partId, cancellationToken);
            return new OkObjectResult(requests.Select(ToChangeRequestDto).ToArray());
        }
        try
        {
            var input = await request.ReadFromJsonAsync<WorkflowChangeRequestCreateRequest>(cancellationToken)
                ?? throw new ArgumentException("A change request is required.");
            var actor = new ApprovalActor(principal.UserId!, principal.IdentityProvider!, principal.UserDetails!);
            var created = await changeRequests.CreateAsync(partId, input.Message, actor, principal.Roles, cancellationToken);
            return new CreatedResult($"/api/workflow/change-requests/{created.Id}", ToChangeRequestDto(created));
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (KeyNotFoundException ex)
        {
            return new NotFoundObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Reads one change request.</summary>
    [Function("WorkflowChangeRequest")]
    public async Task<IActionResult> ChangeRequestAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "workflow/change-requests/{requestId:int}")] HttpRequest request,
        int requestId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        var changeRequest = await changeRequests.GetAsync(requestId, cancellationToken);
        return changeRequest is null ? new NotFoundResult() : new OkObjectResult(ToChangeRequestDto(changeRequest));
    }

    /// <summary>Accepts or declines an open change request.</summary>
    [Function("WorkflowChangeRequestReview")]
    public async Task<IActionResult> ChangeRequestReviewAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "workflow/change-requests/{requestId:int}/review")] HttpRequest request,
        int requestId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            var input = await request.ReadFromJsonAsync<WorkflowChangeRequestReviewRequest>(cancellationToken)
                ?? throw new ArgumentException("A change-request decision is required.");
            var actor = new ApprovalActor(principal.UserId!, principal.IdentityProvider!, principal.UserDetails!);
            var reviewed = await changeRequests.ReviewAsync(requestId, input.Accept, input.Response,
                actor, principal.Roles, cancellationToken);
            return new OkObjectResult(ToChangeRequestDto(reviewed));
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (KeyNotFoundException ex)
        {
            return new NotFoundObjectResult(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Applies an accepted change request as an administrator.</summary>
    [Function("WorkflowChangeRequestApply")]
    public async Task<IActionResult> ChangeRequestApplyAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "workflow/change-requests/{requestId:int}/apply")] HttpRequest request,
        int requestId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            var input = await request.ReadFromJsonAsync<WorkflowLockedChangeRequest>(cancellationToken)
                ?? throw new ArgumentException("A change request application is required.");
            var actor = new ApprovalActor(principal.UserId!, principal.IdentityProvider!, principal.UserDetails!);
            var successor = await changeRequests.ApplyAsync(requestId, input.SubmissionId,
                DecodeRowVersion(input.RowVersion), input.Details, actor, principal.Roles, input.Reason,
                cancellationToken);
            return successor is null
                ? new OkObjectResult(new { Changed = false })
                : await SubmissionResultAsync(successor.Value, cancellationToken);
        }
        catch (FormatException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (DbUpdateConcurrencyException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (KeyNotFoundException ex)
        {
            return new NotFoundObjectResult(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    private static WorkflowSubmissionDto ToSubmissionDto(StoredApprovalSequence stored)
    {
        var sequence = stored.Restore();
        var steps = sequence.Steps.Select(step => new WorkflowStepDto(step.Definition.Key, step.Definition.Name,
            step.Definition.ReviewerRoles.ToArray(), step.Definition.LocksPartWhenApproved, step.Status)).ToArray();
        return new WorkflowSubmissionDto(stored.Id, stored.PartId, stored.IsCurrent,
            Convert.ToBase64String(stored.RowVersion), sequence.IsPartLocked, sequence.IsUsable, steps);
    }

    private async Task<IActionResult> SubmissionResultAsync(Guid submissionId, CancellationToken cancellationToken)
    {
        var stored = await db.ApprovalSequences.AsNoTracking().SingleAsync(item => item.Id == submissionId, cancellationToken);
        var sequence = stored.Restore();
        var dto = new WorkflowSubmissionDto(submissionId, stored.PartId, stored.IsCurrent,
            Convert.ToBase64String(stored.RowVersion), sequence.IsPartLocked, sequence.IsUsable,
            sequence.Steps.Select(step => new WorkflowStepDto(step.Definition.Key, step.Definition.Name,
                step.Definition.ReviewerRoles.ToArray(), step.Definition.LocksPartWhenApproved, step.Status)).ToArray());
        return new CreatedResult($"/api/workflow/submissions/{submissionId}", dto);
    }

    private static WorkflowChangeRequestDto ToChangeRequestDto(PartChangeRequest request) => new(request.Id,
        request.PartId, request.Message, request.Status, request.RequestedById, request.RequestedByProvider,
        request.RequestedByName, request.RequestedAt, request.ReviewedById, request.ReviewedByProvider,
        request.ReviewedByName, request.ReviewedAt, request.Response, request.AppliedSubmissionId);

    /// <summary>Fails closed when a part is unsubmitted, not usable, or differs from its approved snapshot.</summary>
    [Function("WorkflowPartUsability")]
    public async Task<IActionResult> PartUsabilityAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "workflow/parts/{partId:int}/usable")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        var principal = ParsePrincipal(request);
        if (principal is null)
            return new UnauthorizedResult();
        try
        {
            var result = await usability.GetAsync(partId, principal.Roles, cancellationToken);
            return new OkObjectResult(new WorkflowPartUsabilityDto(result.SubmissionId, result.IsUsable));
        }
        catch (UnauthorizedAccessException ex)
        {
            return new ObjectResult(new { message = ex.Message }) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (KeyNotFoundException ex)
        {
            return new NotFoundObjectResult(new { message = ex.Message });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return new ConflictObjectResult(new { message = ex.Message });
        }
    }

    private async Task<IActionResult> DraftMutationResultAsync(int partId, IEnumerable<string> roles, CancellationToken cancellationToken)
    {
        var draft = await drafts.GetAsync(partId, roles, cancellationToken);
        return draft is null ? new NotFoundResult() : new OkObjectResult(ToDraftDto(draft));
    }

    private static WorkflowDraftDto ToDraftDto(PartDraftView draft) => new(
        draft.PartId,
        draft.SubmissionId,
        Convert.ToBase64String(draft.RowVersion),
        draft.IsCurrentSubmission,
        draft.Details,
        draft.AddedAttachments.Select(item => new WorkflowDraftAttachmentDto(item.Id, item.Kind, item.Name,
            item.Notes, item.ContentType, Convert.ToBase64String(item.GetOriginalBytes()),
            Convert.ToBase64String(item.GetThumbnailBytes()))).ToArray(),
        draft.RemovedAttachments.Select(item => new WorkflowDraftBaselineRemovalDto(item.SubmissionId, item.Kind, item.SourceId)).ToArray());

    private async Task<IActionResult> DecisionResultAsync(Guid submissionId, bool changed, CancellationToken cancellationToken)
    {
        var stored = await db.ApprovalSequences.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == submissionId, cancellationToken);
        if (stored is null)
            return new NotFoundResult();
        var sequence = stored.Restore();
        var steps = sequence.Steps.Select(step => new WorkflowStepDto(step.Definition.Key, step.Definition.Name,
            step.Definition.ReviewerRoles.ToArray(), step.Definition.LocksPartWhenApproved, step.Status)).ToArray();
        return new OkObjectResult(new WorkflowDecisionResultDto(changed,
            new WorkflowSubmissionDto(stored.Id, stored.PartId, stored.IsCurrent, Convert.ToBase64String(stored.RowVersion),
                sequence.IsPartLocked, sequence.IsUsable, steps)));
    }

    private static ClientPrincipalWithActor? ParsePrincipal(HttpRequest request)
    {
        var principal = ClientPrincipal.Parse(request.Headers[ClientPrincipal.HeaderName]);
        if (principal is null || string.IsNullOrWhiteSpace(principal.UserId) ||
            string.IsNullOrWhiteSpace(principal.IdentityProvider) || string.IsNullOrWhiteSpace(principal.UserDetails))
            return null;
        return new ClientPrincipalWithActor(principal.UserId, principal.IdentityProvider, principal.UserDetails,
            principal.Roles.ToArray());
    }

    private static byte[] DecodeRowVersion(string rowVersion)
    {
        if (string.IsNullOrWhiteSpace(rowVersion))
            throw new FormatException("A base64 rowversion is required.");
        try
        {
            var bytes = Convert.FromBase64String(rowVersion);
            if (bytes.Length != 8)
                throw new FormatException("The rowversion must contain eight bytes.");
            return bytes;
        }
        catch (FormatException)
        {
            throw new FormatException("The rowversion must be valid base64 containing eight bytes.");
        }
    }

    private sealed record ClientPrincipalWithActor(string UserId, string IdentityProvider, string UserDetails, string[] Roles);

    private sealed record WorkflowSubmitRequest(string? Reason, Guid? RequestId = null, string? ExpectedContentToken = null);
    private sealed record WorkflowDraftSaveRequest(Guid SubmissionId, string? DraftRowVersion, ProductPartDetails Details);
    private sealed record WorkflowDraftAttachmentMetadataRequest(Guid SubmissionId, string DraftRowVersion,
        string Name, string Notes);
    private sealed record WorkflowDraftRemoveRequest(Guid SubmissionId, string DraftRowVersion);
    private sealed record WorkflowDraftBaselineRequest(Guid SubmissionId, string DraftRowVersion, bool Removed);
    private sealed record WorkflowLockedChangeRequest(Guid SubmissionId, string RowVersion,
        ProductPartDetails Details, string? Reason);
    private sealed record WorkflowChangeRequestCreateRequest(string Message);
    private sealed record WorkflowChangeRequestReviewRequest(bool Accept, string? Response);
    private sealed record WorkflowPartUsabilityDto(Guid? SubmissionId, bool IsUsable);
    private sealed record WorkflowChangeRequestDto(int Id, int PartId, string Message, string Status,
        string RequestedById, string RequestedByProvider, string RequestedByName, DateTime RequestedAt,
        string? ReviewedById, string? ReviewedByProvider, string? ReviewedByName, DateTime? ReviewedAt,
        string? Response, Guid? AppliedSubmissionId);
    private sealed record WorkflowDraftSubmitRequest(Guid SubmissionId, string SequenceRowVersion,
        string DraftRowVersion, string? Reason);
    private sealed record WorkflowDraftAttachmentDto(Guid AttachmentId, string Kind, string Name, string Notes,
        string ContentType, string OriginalBase64, string ThumbnailBase64);
    private sealed record WorkflowDraftBaselineRemovalDto(Guid SubmissionId, string Kind, int SourceId);
    private sealed record WorkflowDraftDto(int PartId, Guid SubmissionId, string RowVersion, bool IsCurrentSubmission,
        ProductPartDetails Details, WorkflowDraftAttachmentDto[] AddedAttachments,
        WorkflowDraftBaselineRemovalDto[] RemovedAttachments);
    private sealed record WorkflowDecisionRequest(string RowVersion, string StepKey, string Status, string? Reason);
    private sealed record WorkflowStepDto(string Key, string Name, string[] ReviewerRoles, bool LocksPartWhenApproved, string Status);
    private sealed record WorkflowSubmissionDto(Guid SubmissionId, int PartId, bool IsCurrent, string RowVersion,
        bool IsPartLocked, bool IsUsable, WorkflowStepDto[] Steps);
    private sealed record WorkflowCurrentPartSubmissionDto(int PartId, WorkflowSubmissionDto? Submission);
    private sealed record WorkflowDecisionResultDto(bool Changed, WorkflowSubmissionDto Submission);
}
