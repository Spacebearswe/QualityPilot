using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Azure.Functions.Worker;
using QualityPilot.Application.Approvals;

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
        try
        {
            var details = await request.ReadFromJsonAsync<UseApprovalDetails>(cancellationToken);
            if (details is null) return new BadRequestObjectResult(new { message = "An approval is required." });
            var approval = await approvals.CreateAsync(details, cancellationToken);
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
        if (HttpMethods.IsDelete(request.Method))
        {
            return await approvals.DeleteAsync(id, cancellationToken) ? new NoContentResult() : new NotFoundResult();
        }
        try
        {
            var details = await request.ReadFromJsonAsync<UseApprovalDetails>(cancellationToken);
            if (details is null) return new BadRequestObjectResult(new { message = "An approval is required." });
            return await approvals.UpdateAsync(id, details, cancellationToken) ? new NoContentResult() : new NotFoundResult();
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
