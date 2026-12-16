using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214210000_AddDraftAttachmentRemovals")]
public partial class AddDraftAttachmentRemovals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("IX_PartDrafts_SubmissionId_PartId", "PartDrafts");
        migrationBuilder.AddUniqueConstraint("AK_PartDrafts_SubmissionId_PartId", "PartDrafts", new[] { "SubmissionId", "PartId" });
        migrationBuilder.CreateTable(
            name: "PartDraftAttachmentRemovals",
            columns: table => new
            {
                PartId = table.Column<int>(type: "int", nullable: false),
                SubmissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                SourceId = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PartDraftAttachmentRemovals", item => new { item.PartId, item.Kind, item.SourceId });
                table.ForeignKey("FK_PartDraftAttachmentRemovals_PartDrafts_SubmissionId_PartId",
                    item => new { item.SubmissionId, item.PartId }, "PartDrafts", new[] { "SubmissionId", "PartId" }, onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_PartDraftAttachmentRemovals_PartSubmissionSnapshotAttachments_SubmissionId_Kind_SourceId",
                    item => new { item.SubmissionId, item.Kind, item.SourceId }, "PartSubmissionSnapshotAttachments", new[] { "SnapshotId", "Kind", "SourceId" }, onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("IX_PartDraftAttachmentRemovals_SubmissionId_PartId", "PartDraftAttachmentRemovals", new[] { "SubmissionId", "PartId" });
        migrationBuilder.CreateIndex("IX_PartDraftAttachmentRemovals_SubmissionId_Kind_SourceId", "PartDraftAttachmentRemovals", new[] { "SubmissionId", "Kind", "SourceId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [PartDraftAttachmentRemovals]) THROW 50000, 'Cannot remove saved draft attachment exclusions.', 1;");
        migrationBuilder.DropTable("PartDraftAttachmentRemovals");
        migrationBuilder.DropUniqueConstraint("AK_PartDrafts_SubmissionId_PartId", "PartDrafts");
        migrationBuilder.CreateIndex("IX_PartDrafts_SubmissionId_PartId", "PartDrafts", new[] { "SubmissionId", "PartId" });
    }
}
