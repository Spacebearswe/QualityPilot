using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214150000_AddApprovalDecisionAudits")]
public partial class AddApprovalDecisionAudits : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ApprovalDecisionAudits",
            columns: table => new
            {
                OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                StepKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                SubmissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PartId = table.Column<int>(type: "int", nullable: false),
                PreviousStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                NewStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                UserId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                IdentityProvider = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                UserDetails = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApprovalDecisionAudits", x => new { x.OperationId, x.StepKey });
                table.ForeignKey(name: "FK_ApprovalDecisionAudits_ApprovalSequences_SubmissionId_PartId",
                    columns: x => new { x.SubmissionId, x.PartId }, principalTable: "ApprovalSequences",
                    principalColumns: new[] { "Id", "PartId" }, onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex(name: "IX_ApprovalDecisionAudits_PartId_OccurredAt", table: "ApprovalDecisionAudits", columns: new[] { "PartId", "OccurredAt" });
        migrationBuilder.CreateIndex(name: "IX_ApprovalDecisionAudits_SubmissionId_PartId", table: "ApprovalDecisionAudits", columns: new[] { "SubmissionId", "PartId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "ApprovalDecisionAudits");
}
