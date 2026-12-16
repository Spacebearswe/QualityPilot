using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214130000_AddPartSubmissionSnapshots")]
public partial class AddPartSubmissionSnapshots : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddUniqueConstraint(name: "AK_ApprovalSequences_Id_PartId", table: "ApprovalSequences", columns: new[] { "Id", "PartId" });
        migrationBuilder.CreateTable(
            name: "PartSubmissionSnapshots",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PartId = table.Column<int>(type: "int", nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Manufacturer = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Designation = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ApplicationDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                CapturedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PartSubmissionSnapshots", x => x.Id);
                table.ForeignKey(name: "FK_PartSubmissionSnapshots_ApprovalSequences_Id_PartId", columns: x => new { x.Id, x.PartId },
                    principalTable: "ApprovalSequences", principalColumns: new[] { "Id", "PartId" }, onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateTable(
            name: "PartSubmissionSnapshotAttachments",
            columns: table => new
            {
                SnapshotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                SourceId = table.Column<int>(type: "int", nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Notes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                ProductId = table.Column<int>(type: "int", nullable: true),
                ReplaceId = table.Column<int>(type: "int", nullable: false),
                ReplacedById = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                ContentType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                OriginalBytes = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                ThumbnailBytes = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PartSubmissionSnapshotAttachments", x => new { x.SnapshotId, x.Kind, x.SourceId });
                table.ForeignKey(name: "FK_PartSubmissionSnapshotAttachments_PartSubmissionSnapshots_SnapshotId", column: x => x.SnapshotId,
                    principalTable: "PartSubmissionSnapshots", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex(name: "IX_PartSubmissionSnapshots_Id_PartId", table: "PartSubmissionSnapshots", columns: new[] { "Id", "PartId" }, unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "PartSubmissionSnapshotAttachments");
        migrationBuilder.DropTable(name: "PartSubmissionSnapshots");
        migrationBuilder.DropUniqueConstraint(name: "AK_ApprovalSequences_Id_PartId", table: "ApprovalSequences");
    }
}
