using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214160000_AddApprovalCorrectionMarker")]
public partial class AddApprovalCorrectionMarker : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<bool>(name: "IsCorrection", table: "ApprovalDecisionAudits", type: "bit", nullable: false, defaultValue: false);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropColumn(name: "IsCorrection", table: "ApprovalDecisionAudits");
}
