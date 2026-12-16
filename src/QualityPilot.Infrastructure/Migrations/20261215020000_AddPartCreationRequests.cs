using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

/// <summary>Creates retained part creation results and cancellation tombstones.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261215020000_AddPartCreationRequests")]
public partial class AddPartCreationRequests : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PartCreationRequests",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductId = table.Column<int>(type: "int", nullable: false),
                UserId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                IdentityProvider = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Fingerprint = table.Column<string>(type: "nvarchar(67)", maxLength: 67, nullable: false),
                SnapshotJson = table.Column<string>(type: "nvarchar(max)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PartCreationRequests", item => item.Id);
                table.CheckConstraint("CK_PartCreationRequests_ProductId", "[ProductId] > 0");
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [PartCreationRequests]) THROW 50000, 'Cannot remove retained part creation requests.', 1;");
        migrationBuilder.DropTable(name: "PartCreationRequests");
    }
}
