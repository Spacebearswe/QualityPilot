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

        approvals.MapPost("", () => Results.Problem("Approval changes are unavailable on the standalone API.", statusCode: StatusCodes.Status403Forbidden));
        approvals.MapPut("/{id:int}", () => Results.Problem("Approval changes are unavailable on the standalone API.", statusCode: StatusCodes.Status403Forbidden));
        approvals.MapDelete("/{id:int}", () => Results.Problem("Approval changes are unavailable on the standalone API.", statusCode: StatusCodes.Status403Forbidden));

        var approvalTypes = routes.MapGroup("/api/approval-types");

        approvalTypes.MapGet("", async (ApprovalTypeService service, CancellationToken ct) =>
            Results.Ok(await service.GetAllAsync(ct)));

        approvalTypes.MapGet("/{id:int}", async (int id, ApprovalTypeService service, CancellationToken ct) =>
            await service.GetAsync(id, ct) is { } approvalType ? Results.Ok(approvalType) : Results.NotFound());

        approvalTypes.MapPost("", () => Results.Problem("Approval type changes are unavailable on the standalone API.", statusCode: StatusCodes.Status403Forbidden));
        approvalTypes.MapPut("/{id:int}", () => Results.Problem("Approval type changes are unavailable on the standalone API.", statusCode: StatusCodes.Status403Forbidden));
        approvalTypes.MapDelete("/{id:int}", () => Results.Problem("Approval type changes are unavailable on the standalone API.", statusCode: StatusCodes.Status403Forbidden));
    }
}
