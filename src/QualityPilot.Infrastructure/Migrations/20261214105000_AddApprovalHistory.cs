using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261214105000_AddApprovalHistory")]
public partial class AddApprovalHistory : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(name: "AuditId", table: "UseApprovals", type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()");
        migrationBuilder.AddColumn<int>(name: "PartId", table: "UseApprovals", type: "int", nullable: true);
        migrationBuilder.AddColumn<byte[]>(name: "RowVersion", table: "UseApprovals", type: "rowversion", rowVersion: true, nullable: false);
        migrationBuilder.CreateIndex(name: "IX_UseApprovals_AuditId", table: "UseApprovals", column: "AuditId", unique: true);
        migrationBuilder.CreateIndex(name: "IX_UseApprovals_PartId", table: "UseApprovals", column: "PartId");
        migrationBuilder.AddForeignKey(name: "FK_UseApprovals_ProductParts_PartId", table: "UseApprovals", column: "PartId", principalTable: "ProductParts", principalColumn: "Id", onDelete: ReferentialAction.SetNull);
        migrationBuilder.CreateTable(
            name: "ApprovalHistory",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                ApprovalAuditId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PartId = table.Column<int>(type: "int", nullable: false),
                ApprovalTypeId = table.Column<int>(type: "int", nullable: false),
                EventType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                PreviousStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                NewStatus = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                OccurredAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                UserId = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                IdentityProvider = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                UserDetails = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                Reason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_ApprovalHistory", x => x.Id));
        migrationBuilder.CreateIndex(name: "IX_ApprovalHistory_PartId_OccurredAt", table: "ApprovalHistory", columns: new[] { "PartId", "OccurredAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "ApprovalHistory");
        migrationBuilder.DropForeignKey(name: "FK_UseApprovals_ProductParts_PartId", table: "UseApprovals");
        migrationBuilder.DropIndex(name: "IX_UseApprovals_AuditId", table: "UseApprovals");
        migrationBuilder.DropIndex(name: "IX_UseApprovals_PartId", table: "UseApprovals");
        migrationBuilder.DropColumn(name: "AuditId", table: "UseApprovals");
        migrationBuilder.DropColumn(name: "PartId", table: "UseApprovals");
        migrationBuilder.DropColumn(name: "RowVersion", table: "UseApprovals");
    }
}
