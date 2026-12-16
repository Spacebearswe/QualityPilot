using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using QualityPilot.Infrastructure.Persistence;

namespace QualityPilot.Functions.Tests;

public sealed class UploadReservationModelTests
{
    [Fact]
    public void ModelSnapshot_UploadReservationMapping_MatchesRuntimeModel()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=unused;Integrated Security=true;TrustServerCertificate=true").Options;
        using var db = new ApplicationDbContext(options);
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot!.Model;
        var initialized = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot, designTime: true);
        var model = db.GetService<IDesignTimeModel>().Model;
        var differences = db.GetService<IMigrationsModelDiffer>().GetDifferences(initialized.GetRelationalModel(), model.GetRelationalModel());
        Assert.DoesNotContain(differences, operation => operation switch
        {
            TableOperation table => table.Name == "PartUploadReservations",
            ColumnOperation column => column.Table == "PartUploadReservations",
            CreateIndexOperation index => index.Table == "PartUploadReservations",
            DropIndexOperation index => index.Table == "PartUploadReservations",
            AddCheckConstraintOperation constraint => constraint.Table == "PartUploadReservations",
            DropCheckConstraintOperation constraint => constraint.Table == "PartUploadReservations",
            _ => false
        });
    }
}
