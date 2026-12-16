using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using QualityPilot.Infrastructure.Persistence;

#nullable disable

namespace QualityPilot.Infrastructure.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261215010000_AddUploadReservationCompletion")]
public partial class AddUploadReservationCompletion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "AttachmentId", table: "PartUploadReservations", type: "int", nullable: true);
        migrationBuilder.AddColumn<string>(name: "ContentFingerprint", table: "PartUploadReservations", type: "nvarchar(67)", maxLength: 67, nullable: true);
        migrationBuilder.AddCheckConstraint(name: "CK_PartUploadReservations_Completion", table: "PartUploadReservations",
            sql: "([AttachmentId] IS NULL AND [ContentFingerprint] IS NULL) OR ([AttachmentId] IS NOT NULL AND [AttachmentId] > 0 AND [ContentFingerprint] IS NOT NULL AND [IsCancelled] = 0)");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [PartUploadReservations] WHERE [AttachmentId] IS NOT NULL) THROW 50000, 'Cannot remove completed upload records.', 1;");
        migrationBuilder.DropCheckConstraint(name: "CK_PartUploadReservations_Completion", table: "PartUploadReservations");
        migrationBuilder.DropColumn(name: "AttachmentId", table: "PartUploadReservations");
        migrationBuilder.DropColumn(name: "ContentFingerprint", table: "PartUploadReservations");
    }
}
