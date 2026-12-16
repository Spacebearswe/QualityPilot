using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214190000_AddPartMetadataDrafts")]
public partial class AddPartMetadataDrafts : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PartDrafts",
            columns: table => new
            {
                PartId = table.Column<int>(type: "int", nullable: false),
                SubmissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Description = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Manufacturer = table.Column<string>(type: "nvarchar(max)", nullable: false),
                Designation = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ApplicationDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false),
                LastOperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PartDrafts", item => item.PartId);
                table.ForeignKey(name: "FK_PartDrafts_ApprovalSequences_SubmissionId_PartId",
                    columns: item => new { item.SubmissionId, item.PartId }, principalTable: "ApprovalSequences",
                    principalColumns: new[] { "Id", "PartId" }, onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex(name: "IX_PartDrafts_SubmissionId_PartId", table: "PartDrafts", columns: new[] { "SubmissionId", "PartId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [PartDrafts]) THROW 50000, 'Cannot remove part drafts while saved drafts exist.', 1;");
        migrationBuilder.DropTable(name: "PartDrafts");
    }
}
