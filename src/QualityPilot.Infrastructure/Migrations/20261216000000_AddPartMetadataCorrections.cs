using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

/// <summary>Retains audited administrator part metadata corrections.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261216000000_AddPartMetadataCorrections")]
public partial class AddPartMetadataCorrections : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PartMetadataCorrections",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AuditOrder = table.Column<long>(type: "bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                PartId = table.Column<int>(type: "int", nullable: false),
                SubmissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                UserId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                IdentityProvider = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                UserDetails = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                RequestFingerprint = table.Column<string>(type: "nvarchar(67)", maxLength: 67, nullable: false),
                BeforeJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                AfterJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                ProductIdsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                BeforeToken = table.Column<string>(type: "nvarchar(67)", maxLength: 67, nullable: false),
                AfterToken = table.Column<string>(type: "nvarchar(67)", maxLength: 67, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PartMetadataCorrections", item => item.Id);
                table.CheckConstraint("CK_PartMetadataCorrections_PartId", "[PartId] > 0");
            });
        migrationBuilder.CreateIndex(name: "IX_PartMetadataCorrections_PartId_OccurredAt", table: "PartMetadataCorrections", columns: ["PartId", "OccurredAt"]);
        migrationBuilder.CreateIndex(name: "IX_PartMetadataCorrections_PartId_SubmissionId_AuditOrder", table: "PartMetadataCorrections", columns: ["PartId", "SubmissionId", "AuditOrder"]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [PartMetadataCorrections]) THROW 50000, 'Cannot remove retained part metadata corrections.', 1;");
        migrationBuilder.DropTable(name: "PartMetadataCorrections");
    }
}
