using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214220000_LinkAppliedPartChangeRequests")]
public partial class LinkAppliedPartChangeRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(name: "AppliedSubmissionId", table: "PartChangeRequests", type: "uniqueidentifier", nullable: true);
        migrationBuilder.CreateIndex(name: "IX_PartChangeRequests_AppliedSubmissionId", table: "PartChangeRequests",
            column: "AppliedSubmissionId", unique: true, filter: "[AppliedSubmissionId] IS NOT NULL");
        migrationBuilder.AddForeignKey(name: "FK_PartChangeRequests_PartSubmissionAudits_AppliedSubmissionId",
            table: "PartChangeRequests", column: "AppliedSubmissionId", principalTable: "PartSubmissionAudits",
            principalColumn: "SubmissionId", onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [PartChangeRequests] WHERE [AppliedSubmissionId] IS NOT NULL OR [Status] = 'Applied') THROW 50000, 'Cannot remove applied change request links while records exist.', 1;");
        migrationBuilder.DropForeignKey(name: "FK_PartChangeRequests_PartSubmissionAudits_AppliedSubmissionId", table: "PartChangeRequests");
        migrationBuilder.DropIndex(name: "IX_PartChangeRequests_AppliedSubmissionId", table: "PartChangeRequests");
        migrationBuilder.DropColumn(name: "AppliedSubmissionId", table: "PartChangeRequests");
    }
}
