using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214200000_AddPartDraftAttachments")]
public partial class AddPartDraftAttachments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PartDraftAttachments",
            columns: table => new
            {
                PartId = table.Column<int>(type: "int", nullable: false),
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Notes = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                ContentType = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                OriginalBytes = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                ThumbnailBytes = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PartDraftAttachments", item => new { item.PartId, item.Id });
                table.ForeignKey("FK_PartDraftAttachments_PartDrafts_PartId", item => item.PartId,
                    "PartDrafts", "PartId", onDelete: ReferentialAction.Restrict);
            });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [PartDraftAttachments]) THROW 50000, 'Cannot remove saved draft attachments.', 1;");
        migrationBuilder.DropTable(name: "PartDraftAttachments");
    }
}
