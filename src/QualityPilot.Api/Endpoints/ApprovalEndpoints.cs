using QualityPilot.Application.Approvals;

namespace QualityPilot.Api.Endpoints;

public static class ApprovalEndpoints
{
    public static void MapApprovalEndpoints(this IEndpointRouteBuilder routes)
    {
        var approvals = routes.MapGroup("/api/approvals");

        approvals.MapGet("", async (UseApprovalService service, CancellationToken ct) =>
            Results.Ok(await service.GetAllAsync(ct)));

        approvals.MapGet("/{id:int}", async (int id, UseApprovalService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } approval ? Results.Ok(approval) : Results.NotFound());

        approvals.MapPost("", async (UseApprovalDetails details, UseApprovalService service, CancellationToken ct) =>
        {
            try
            {
                var approval = await service.CreateAsync(details, ct);
                return Results.Created($"/api/approvals/{approval.Id}", approval);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        approvals.MapPut("/{id:int}", async (int id, UseApprovalDetails details, UseApprovalService service, CancellationToken ct) =>
        {
            try
            {
                return await service.UpdateAsync(id, details, ct) ? Results.NoContent() : Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        approvals.MapDelete("/{id:int}", async (int id, UseApprovalService service, CancellationToken ct) =>
            await service.DeleteAsync(id, ct) ? Results.NoContent() : Results.NotFound());

        var approvalTypes = routes.MapGroup("/api/approval-types");

        approvalTypes.MapGet("", async (ApprovalTypeService service, CancellationToken ct) =>
            Results.Ok(await service.GetAllAsync(ct)));

        approvalTypes.MapGet("/{id:int}", async (int id, ApprovalTypeService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } approvalType ? Results.Ok(approvalType) : Results.NotFound());

        approvalTypes.MapPost("", async (ApprovalTypeDetails details, ApprovalTypeService service, CancellationToken ct) =>
        {
            try
            {
                var approvalType = await service.CreateAsync(details, ct);
                return Results.Created($"/api/approval-types/{approvalType.Id}", approvalType);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        approvalTypes.MapPut("/{id:int}", async (int id, ApprovalTypeDetails details, ApprovalTypeService service, CancellationToken ct) =>
        {
            try
            {
                return await service.UpdateAsync(id, details, ct) ? Results.NoContent() : Results.NotFound();
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { message = ex.Message });
            }
        });

        approvalTypes.MapDelete("/{id:int}", async (int id, ApprovalTypeService service, CancellationToken ct) =>
            await service.DeleteAsync(id, ct) switch
            {
                ApprovalTypeDeleteResult.Deleted => Results.NoContent(),
                ApprovalTypeDeleteResult.NotFound => Results.NotFound(),
                ApprovalTypeDeleteResult.InUse => Results.Conflict(new { message = "This approval type is referenced by existing approvals." }),
                _ => throw new InvalidOperationException("Unknown approval type deletion result.")
            });
    }
}
