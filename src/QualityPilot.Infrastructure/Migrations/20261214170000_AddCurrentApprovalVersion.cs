using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214170000_AddCurrentApprovalVersion")]
public partial class AddCurrentApprovalVersion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT [PartId] FROM [ApprovalSequences] GROUP BY [PartId] HAVING COUNT(*) > 1) THROW 50000, 'Multiple approval sequences exist for a part; resolve the current version before migrating.', 1;");
        migrationBuilder.DropIndex(name: "IX_ApprovalSequences_PartId", table: "ApprovalSequences");
        migrationBuilder.AddColumn<bool>(name: "IsCurrent", table: "ApprovalSequences", type: "bit", nullable: false, defaultValue: true);
        migrationBuilder.CreateIndex(name: "IX_ApprovalSequences_PartId", table: "ApprovalSequences", column: "PartId", unique: true, filter: "[IsCurrent] = 1");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [ApprovalSequences] WHERE [IsCurrent] = 0) THROW 50000, 'Cannot remove version information while historical approval sequences exist.', 1;");
        migrationBuilder.DropIndex(name: "IX_ApprovalSequences_PartId", table: "ApprovalSequences");
        migrationBuilder.DropColumn(name: "IsCurrent", table: "ApprovalSequences");
        migrationBuilder.CreateIndex(name: "IX_ApprovalSequences_PartId", table: "ApprovalSequences", column: "PartId");
    }
}
