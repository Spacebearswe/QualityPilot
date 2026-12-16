using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

/// <summary>Retains audit and idempotency outcomes for administrator part-copy corrections.</summary>
[DbContext(typeof(ApplicationDbContext))]
[Migration("20261216020000_AddPartCorrectionCopyOperations")]
public partial class AddPartCorrectionCopyOperations : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PartCorrectionCopyOperations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AuditOrder = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("SqlServer:Identity", "1, 1"),
                SourcePartId = table.Column<int>(type: "int", nullable: false),
                ProductId = table.Column<int>(type: "int", nullable: false),
                CopyPartId = table.Column<int>(type: "int", nullable: false),
                UserId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                IdentityProvider = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                UserDetails = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
                RequestFingerprint = table.Column<string>(type: "nvarchar(67)", maxLength: 67, nullable: false),
                BeforeJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                AfterJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                SourceProductIdsJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                SourceContentToken = table.Column<string>(type: "nvarchar(67)", maxLength: 67, nullable: false),
                CopyContentToken = table.Column<string>(type: "nvarchar(67)", maxLength: 67, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PartCorrectionCopyOperations", item => item.Id);
                table.CheckConstraint("CK_PartCorrectionCopyOperations_Ids", "[SourcePartId] > 0 AND [ProductId] > 0 AND [CopyPartId] > 0");
            });
        migrationBuilder.CreateIndex(name: "IX_PartCorrectionCopyOperations_SourcePartId_OccurredAt", table: "PartCorrectionCopyOperations", columns: ["SourcePartId", "OccurredAt"]);
        migrationBuilder.CreateIndex(name: "IX_PartCorrectionCopyOperations_SourcePartId_AuditOrder", table: "PartCorrectionCopyOperations", columns: ["SourcePartId", "AuditOrder"]);
        migrationBuilder.CreateIndex(name: "IX_PartCorrectionCopyOperations_ProductId_OccurredAt", table: "PartCorrectionCopyOperations", columns: ["ProductId", "OccurredAt"]);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [PartCorrectionCopyOperations]) THROW 50000, 'Cannot remove retained part correction copy audit records.', 1;");
        migrationBuilder.DropTable(name: "PartCorrectionCopyOperations");
    }
}
