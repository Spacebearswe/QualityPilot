using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

/// <summary>Retains cancellation fences for uncertain correction operations.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261216010000_AddPartCorrectionCancellations")]
public partial class AddPartCorrectionCancellations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PartCorrectionCancellations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PartId = table.Column<int>(type: "int", nullable: false),
                RequestFingerprint = table.Column<string>(type: "nvarchar(67)", maxLength: 67, nullable: false),
                CancelledAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PartCorrectionCancellations", item => item.Id);
                table.CheckConstraint("CK_PartCorrectionCancellations_PartId", "[PartId] > 0");
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [PartCorrectionCancellations]) THROW 50000, 'Cannot remove retained correction cancellation fences.', 1;");
        migrationBuilder.DropTable(name: "PartCorrectionCancellations");
    }
}
