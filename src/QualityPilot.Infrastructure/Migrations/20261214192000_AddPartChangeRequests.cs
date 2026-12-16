using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214192000_AddPartChangeRequests")]
public partial class AddPartChangeRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PartChangeRequests",
            columns: table => new
            {
                Id = table.Column<int>(type: "int", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                PartId = table.Column<int>(type: "int", nullable: false),
                Message = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                RequestedById = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                RequestedByProvider = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                RequestedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                ReviewedById = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                ReviewedByProvider = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                ReviewedByName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                ReviewedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                Response = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PartChangeRequests", item => item.Id);
                table.ForeignKey(name: "FK_PartChangeRequests_ProductParts_PartId", column: item => item.PartId,
                    principalTable: "ProductParts", principalColumn: "Id", onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex(name: "IX_PartChangeRequests_PartId", table: "PartChangeRequests", column: "PartId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [PartChangeRequests]) THROW 50000, 'Cannot remove change requests while records exist.', 1;");
        migrationBuilder.DropTable(name: "PartChangeRequests");
    }
}
