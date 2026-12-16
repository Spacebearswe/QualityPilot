using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214140000_AddPartSubmissionAudits")]
public partial class AddPartSubmissionAudits : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PartSubmissionAudits",
            columns: table => new
            {
                SubmissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PartId = table.Column<int>(type: "int", nullable: false),
                UserId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                IdentityProvider = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                UserDetails = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PartSubmissionAudits", x => x.SubmissionId);
                table.ForeignKey(name: "FK_PartSubmissionAudits_ApprovalSequences_SubmissionId_PartId",
                    columns: x => new { x.SubmissionId, x.PartId }, principalTable: "ApprovalSequences",
                    principalColumns: new[] { "Id", "PartId" }, onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex(name: "IX_PartSubmissionAudits_PartId_OccurredAt", table: "PartSubmissionAudits", columns: new[] { "PartId", "OccurredAt" });
        migrationBuilder.CreateIndex(name: "IX_PartSubmissionAudits_SubmissionId_PartId", table: "PartSubmissionAudits", columns: new[] { "SubmissionId", "PartId" }, unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable(name: "PartSubmissionAudits");
}
