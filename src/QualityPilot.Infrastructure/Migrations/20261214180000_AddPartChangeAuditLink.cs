using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214180000_AddPartChangeAuditLink")]
public partial class AddPartChangeAuditLink : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<Guid>(name: "PreviousSubmissionId", table: "PartSubmissionAudits", type: "uniqueidentifier", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [PartSubmissionAudits] WHERE [PreviousSubmissionId] IS NOT NULL) THROW 50000, 'Cannot remove part change audit links while they exist.', 1;");
        migrationBuilder.DropColumn(name: "PreviousSubmissionId", table: "PartSubmissionAudits");
    }
}
