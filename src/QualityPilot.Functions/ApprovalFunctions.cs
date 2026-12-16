using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using Microsoft.EntityFrameworkCore;
using QualityPilot.Application.Approvals;
using QualityPilot.Functions.Security;

namespace QualityPilot.Functions;

/// <summary>HTTP functions for approvals and approval types.</summary>
public sealed class ApprovalFunctions(UseApprovalService approvals, ApprovalTypeService types)
{
    /// <summary>Lists or creates approvals.</summary>
    [Function("Approvals")]
    public async Task<IActionResult> ApprovalsAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", Route = "approvals")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        if (HttpMethods.IsGet(request.Method))
        {
            return new OkObjectResult(await approvals.GetAllAsync(cancellationToken));
        }
        var actor = GetActor(request);
        if (actor is null) return new UnauthorizedResult();
        try
        {
            var details = await request.ReadFromJsonAsync<CreateUseApprovalDetails>(cancellationToken);
            if (details is null) return new BadRequestObjectResult(new { message = "An approval is required." });
            var approval = await approvals.CreateAsync(details, actor, cancellationToken);
            return new CreatedResult($"/api/approvals/{approval.Id}", approval);
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid approval JSON." });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Gets, updates, or deletes an approval.</summary>
    [Function("Approval")]
    public async Task<IActionResult> ApprovalAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "put", "delete", Route = "approvals/{id:int}")] HttpRequest request,
        int id, CancellationToken cancellationToken)
    {
        if (HttpMethods.IsGet(request.Method))
        {
            var approval = await approvals.GetAsync(id, cancellationToken);
            return approval is null ? new NotFoundResult() : new OkObjectResult(approval);
        }
        var actor = GetActor(request);
        if (actor is null) return new UnauthorizedResult();
        try
        {
            if (HttpMethods.IsDelete(request.Method))
            {
                return await approvals.DeleteAsync(id, cancellationToken) ? new NoContentResult() : new NotFoundResult();
            }
            var details = await request.ReadFromJsonAsync<UpdateUseApprovalDetails>(cancellationToken);
            if (details is null) return new BadRequestObjectResult(new { message = "An approval is required." });
            return await approvals.UpdateAsync(id, details, actor, cancellationToken) ? new NoContentResult() : new NotFoundResult();
        }
        catch (DbUpdateConcurrencyException)
        {
            return new ConflictObjectResult(new { message = "The approval changed concurrently. Reload it and try again." });
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid approval JSON." });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Returns retained approval history for a shared part.</summary>
    [Function("PartApprovalHistory")]
    public async Task<IActionResult> PartApprovalHistoryAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", Route = "approvals/parts/{partId:int}/history")] HttpRequest request,
        int partId, CancellationToken cancellationToken)
    {
        var history = await approvals.GetPartHistoryAsync(partId, cancellationToken);
        return history is null ? new NotFoundResult() : new OkObjectResult(history);
    }

    private static ApprovalActor? GetActor(HttpRequest request)
    {
        var principal = ClientPrincipal.Parse(request.Headers[ClientPrincipal.HeaderName]);
        return principal is null || string.IsNullOrWhiteSpace(principal.UserId) ||
            string.IsNullOrWhiteSpace(principal.IdentityProvider) || string.IsNullOrWhiteSpace(principal.UserDetails)
            ? null
            : new ApprovalActor(principal.UserId, principal.IdentityProvider, principal.UserDetails);
    }

    /// <summary>Lists or creates approval types.</summary>
    [Function("ApprovalTypes")]
    public async Task<IActionResult> ApprovalTypesAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", Route = "approval-types")] HttpRequest request,
        CancellationToken cancellationToken)
    {
        if (HttpMethods.IsGet(request.Method))
        {
            return new OkObjectResult(await types.GetAllAsync(cancellationToken));
        }
        try
        {
            var details = await request.ReadFromJsonAsync<ApprovalTypeDetails>(cancellationToken);
            if (details is null) return new BadRequestObjectResult(new { message = "An approval type is required." });
            var type = await types.CreateAsync(details, cancellationToken);
            return new CreatedResult($"/api/approval-types/{type.Id}", type);
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid approval type JSON." });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
    }

    /// <summary>Gets, updates, or deletes an approval type.</summary>
    [Function("ApprovalType")]
    public async Task<IActionResult> ApprovalTypeAsync(
        [HttpTrigger(AuthorizationLevel.Anonymous, "get", "put", "delete", Route = "approval-types/{id:int}")] HttpRequest request,
        int id, CancellationToken cancellationToken)
    {
        if (HttpMethods.IsGet(request.Method))
        {
            var type = await types.GetAsync(id, cancellationToken);
            return type is null ? new NotFoundResult() : new OkObjectResult(type);
        }
        if (HttpMethods.IsDelete(request.Method))
        {
            return await types.DeleteAsync(id, cancellationToken) switch
            {
                ApprovalTypeDeleteResult.Deleted => new NoContentResult(),
                ApprovalTypeDeleteResult.NotFound => new NotFoundResult(),
                ApprovalTypeDeleteResult.InUse => new ConflictObjectResult(new { message = "This approval type is referenced by existing approvals." }),
                _ => throw new InvalidOperationException("Unknown approval type deletion result.")
            };
        }
        try
        {
            var details = await request.ReadFromJsonAsync<ApprovalTypeDetails>(cancellationToken);
            if (details is null) return new BadRequestObjectResult(new { message = "An approval type is required." });
            return await types.UpdateAsync(id, details, cancellationToken) ? new NoContentResult() : new NotFoundResult();
        }
        catch (JsonException)
        {
            return new BadRequestObjectResult(new { message = "Invalid approval type JSON." });
        }
        catch (ArgumentException ex)
        {
            return new BadRequestObjectResult(new { message = ex.Message });
        }
    }
}
