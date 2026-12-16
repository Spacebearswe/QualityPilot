using Microsoft.EntityFrameworkCore;
using QualityPilot.Domain.Entities;

namespace QualityPilot.Infrastructure.Persistence;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : DbContext(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductPart> ProductParts => Set<ProductPart>();
    public DbSet<ApprovalType> ApprovalTypes => Set<ApprovalType>();
    public DbSet<UseApproval> UseApprovals => Set<UseApproval>();
    public DbSet<ApprovalHistory> ApprovalHistory => Set<ApprovalHistory>();
    public DbSet<StoredApprovalSequence> ApprovalSequences => Set<StoredApprovalSequence>();
    public DbSet<StoredPartSnapshot> PartSubmissionSnapshots => Set<StoredPartSnapshot>();
    public DbSet<StoredPartDraft> PartDrafts => Set<StoredPartDraft>();
    public DbSet<StoredDraftAttachment> PartDraftAttachments => Set<StoredDraftAttachment>();
    public DbSet<StoredDraftAttachmentRemoval> PartDraftAttachmentRemovals => Set<StoredDraftAttachmentRemoval>();
    public DbSet<StoredPartUploadReservation> PartUploadReservations => Set<StoredPartUploadReservation>();
    public DbSet<StoredPartCreationRequest> PartCreationRequests => Set<StoredPartCreationRequest>();
    public DbSet<PartSubmissionAudit> PartSubmissionAudits => Set<PartSubmissionAudit>();
    public DbSet<ApprovalDecisionAudit> ApprovalDecisionAudits => Set<ApprovalDecisionAudit>();
    public DbSet<PartMetadataCorrection> PartMetadataCorrections => Set<PartMetadataCorrection>();
    public DbSet<PartCorrectionCancellation> PartCorrectionCancellations => Set<PartCorrectionCancellation>();
    public DbSet<PartCorrectionCopyOperation> PartCorrectionCopyOperations => Set<PartCorrectionCopyOperation>();
    public DbSet<PartChangeRequest> PartChangeRequests => Set<PartChangeRequest>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentBlob> DocumentBlobs => Set<DocumentBlob>();
    public DbSet<Picture> Pictures => Set<Picture>();
    public DbSet<PictureBlob> PictureBlobs => Set<PictureBlob>();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
}
