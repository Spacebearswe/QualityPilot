using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261215000000_AddPartUploadReservations")]
public partial class AddPartUploadReservations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PartUploadReservations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PartId = table.Column<int>(type: "int", nullable: false),
                Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                UserId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                IdentityProvider = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                IsCancelled = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PartUploadReservations", item => item.Id);
                table.CheckConstraint("CK_PartUploadReservations_Kind", "[Kind] IN ('Document', 'Picture')");
            });
        migrationBuilder.CreateIndex(name: "IX_PartUploadReservations_PartId_IsCancelled",
            table: "PartUploadReservations", columns: new[] { "PartId", "IsCancelled" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [PartUploadReservations]) THROW 50000, 'Cannot remove upload reservations while records exist.', 1;");
        migrationBuilder.DropTable(name: "PartUploadReservations");
    }
}
