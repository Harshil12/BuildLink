using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;

namespace BuildLink.Api.Data;

public sealed class BuildLinkDbContext(DbContextOptions<BuildLinkDbContext> options) : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<ProfessionalCategory> ProfessionalCategories => Set<ProfessionalCategory>();
    public DbSet<ProfessionalProfile> ProfessionalProfiles => Set<ProfessionalProfile>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<CompanyMember> CompanyMembers => Set<CompanyMember>();
    public DbSet<CompanySpecialisation> CompanySpecialisations => Set<CompanySpecialisation>();
    public DbSet<CompanyOwnershipTransfer> CompanyOwnershipTransfers => Set<CompanyOwnershipTransfer>();
    public DbSet<JobListing> JobListings => Set<JobListing>();
    public DbSet<JobSkill> JobSkills => Set<JobSkill>();
    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    public DbSet<ApplicationStatusHistory> ApplicationStatusHistory => Set<ApplicationStatusHistory>();
    public DbSet<ProjectEnquiry> ProjectEnquiries => Set<ProjectEnquiry>();
    public DbSet<EnquiryStatusHistory> EnquiryStatusHistory => Set<EnquiryStatusHistory>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<PortfolioProject> PortfolioProjects => Set<PortfolioProject>();
    public DbSet<ProjectCollaborator> ProjectCollaborators => Set<ProjectCollaborator>();
    public DbSet<VerificationRequest> VerificationRequests => Set<VerificationRequest>();
    public DbSet<ProfileEntry> ProfileEntries => Set<ProfileEntry>();
    public DbSet<SavedJob> SavedJobs => Set<SavedJob>();
    public DbSet<SavedProfessional> SavedProfessionals => Set<SavedProfessional>();
    public DbSet<SavedCompany> SavedCompanies => Set<SavedCompany>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AccountDeletionRequest> AccountDeletionRequests => Set<AccountDeletionRequest>();
    public DbSet<PortfolioMedia> PortfolioMedia => Set<PortfolioMedia>();
    public DbSet<AccountOnboarding> AccountOnboarding => Set<AccountOnboarding>();
    public DbSet<CompanyInvitation> CompanyInvitations => Set<CompanyInvitation>();
    public DbSet<VerificationDocument> VerificationDocuments => Set<VerificationDocument>();
    public DbSet<ContentReport> ContentReports => Set<ContentReport>();
    public DbSet<ResumeDocument> ResumeDocuments => Set<ResumeDocument>();
    public DbSet<AccountModeration> AccountModerations => Set<AccountModeration>();
    public DbSet<CompanyLocation> CompanyLocations => Set<CompanyLocation>();
    public DbSet<VerificationDecisionHistory> VerificationDecisionHistory => Set<VerificationDecisionHistory>();
    public DbSet<BrandImage> BrandImages => Set<BrandImage>();
    public DbSet<Specialisation> Specialisations => Set<Specialisation>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<ProfileSpecialisation> ProfileSpecialisations => Set<ProfileSpecialisation>();
    public DbSet<ProfileSkill> ProfileSkills => Set<ProfileSkill>();
    public DbSet<ProfileCategory> ProfileCategories => Set<ProfileCategory>();
    public DbSet<StorageDeletion> StorageDeletions => Set<StorageDeletion>();
    public DbSet<DeletionCleanupReceipt> DeletionCleanupReceipts => Set<DeletionCleanupReceipt>();
    public DbSet<StorageUploadIntent> StorageUploadIntents => Set<StorageUploadIntent>();
    public DbSet<AccountRetentionHold> AccountRetentionHolds => Set<AccountRetentionHold>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        var accountHold = modelBuilder.Entity<AccountRetentionHold>();
        accountHold.HasKey(x => x.UserId);
        accountHold.HasOne<IdentityUser>().WithOne().HasForeignKey<AccountRetentionHold>(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        accountHold.Property(x => x.Version).IsConcurrencyToken();
        var brandImage = modelBuilder.Entity<BrandImage>();
        brandImage.HasKey(x => x.Id);
        brandImage.HasOne<ProfessionalProfile>().WithMany().HasForeignKey(x => x.ProfessionalProfileId).OnDelete(DeleteBehavior.Cascade);
        brandImage.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        brandImage.Property(x => x.Kind).HasMaxLength(20).IsRequired();
        brandImage.Property(x => x.StorageKey).HasMaxLength(200).IsRequired();
        brandImage.Property(x => x.ContentType).HasMaxLength(50).IsRequired();
        brandImage.Property(x => x.Version).IsConcurrencyToken();
        brandImage.HasIndex(x => new { x.ProfessionalProfileId, x.Kind }).IsUnique().HasFilter("\"ProfessionalProfileId\" IS NOT NULL");
        brandImage.HasIndex(x => new { x.CompanyId, x.Kind }).IsUnique().HasFilter("\"CompanyId\" IS NOT NULL");
        brandImage.ToTable(table => table.HasCheckConstraint("CK_BrandImages_OwnerKind", "(\"ProfessionalProfileId\" IS NOT NULL AND \"CompanyId\" IS NULL AND \"Kind\" IN ('photo','cover')) OR (\"CompanyId\" IS NOT NULL AND \"ProfessionalProfileId\" IS NULL AND \"Kind\" IN ('logo','cover'))"));
        var storageDeletion = modelBuilder.Entity<StorageDeletion>();
        storageDeletion.HasKey(x => x.Id);
        storageDeletion.Property(x => x.StorageKey).HasMaxLength(200).IsRequired();
        storageDeletion.HasIndex(x => x.CreatedAtUtc);
        storageDeletion.HasOne<DeletionCleanupReceipt>().WithMany().HasForeignKey(x => x.DeletionRequestId).OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<DeletionCleanupReceipt>().HasKey(x => x.RequestId);
        var uploadIntent = modelBuilder.Entity<StorageUploadIntent>();
        uploadIntent.HasKey(x => x.Id);
        uploadIntent.Property(x => x.StorageKey).HasMaxLength(200).IsRequired();
        uploadIntent.HasIndex(x => x.StorageKey).IsUnique();
        uploadIntent.HasIndex(x => x.CreatedAtUtc);
        uploadIntent.HasIndex(x => x.OwnerUserId);
        uploadIntent.HasOne<DeletionCleanupReceipt>().WithMany().HasForeignKey(x => x.DeletionRequestId).OnDelete(DeleteBehavior.Restrict);
        var specialisation = modelBuilder.Entity<Specialisation>();
        specialisation.HasKey(x => x.Id);
        specialisation.HasOne<ProfessionalCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        specialisation.Property(x => x.Name).HasMaxLength(100).IsRequired();
        specialisation.HasIndex(x => new { x.CategoryId, x.Name }).IsUnique();
        var skill = modelBuilder.Entity<Skill>();
        skill.HasKey(x => x.Id);
        skill.Property(x => x.Name).HasMaxLength(100).IsRequired();
        skill.HasIndex(x => x.Name).IsUnique();
        var profileSpecialisation = modelBuilder.Entity<ProfileSpecialisation>();
        profileSpecialisation.HasKey(x => new { x.ProfileId, x.SpecialisationId });
        profileSpecialisation.HasOne<ProfessionalProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
        profileSpecialisation.HasOne<Specialisation>().WithMany().HasForeignKey(x => x.SpecialisationId).OnDelete(DeleteBehavior.Restrict);
        var profileSkill = modelBuilder.Entity<ProfileSkill>();
        profileSkill.HasKey(x => new { x.ProfileId, x.SkillId });
        profileSkill.HasOne<ProfessionalProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
        profileSkill.HasOne<Skill>().WithMany().HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Restrict);
        var accountModeration = modelBuilder.Entity<AccountModeration>();
        accountModeration.HasKey(x => x.UserId);
        accountModeration.HasOne<IdentityUser>().WithOne().HasForeignKey<AccountModeration>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        accountModeration.Property(x => x.Reason).HasMaxLength(1000).IsRequired();
        accountModeration.Property(x => x.Version).IsConcurrencyToken();
        var resume = modelBuilder.Entity<ResumeDocument>();
        resume.HasKey(x => x.Id);
        resume.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        resume.Property(x => x.StorageKey).HasMaxLength(200).IsRequired();
        resume.Property(x => x.DisplayName).HasMaxLength(160).IsRequired();
        resume.HasIndex(x => x.StorageKey).IsUnique();
        var report = modelBuilder.Entity<ContentReport>();
        report.HasKey(x => x.Id);
        report.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.ReporterUserId).OnDelete(DeleteBehavior.Restrict);
        report.Property(x => x.ResourceType).HasMaxLength(20).IsRequired();
        report.Property(x => x.Reason).HasMaxLength(2000).IsRequired();
        report.Property(x => x.Status).HasMaxLength(20).IsRequired();
        report.Property(x => x.ResolutionNote).HasMaxLength(1000).IsRequired();
        report.Property(x => x.Version).IsConcurrencyToken();
        report.ToTable(table =>
        {
            table.HasCheckConstraint("CK_ContentReports_Type", "\"ResourceType\" IN ('Professional', 'Company', 'Job', 'Portfolio')");
            table.HasCheckConstraint("CK_ContentReports_Status", "\"Status\" IN ('Open', 'Resolved', 'Dismissed')");
        });
        var document = modelBuilder.Entity<VerificationDocument>();
        document.HasKey(x => x.Id);
        document.HasOne<VerificationRequest>().WithMany().HasForeignKey(x => x.VerificationRequestId).OnDelete(DeleteBehavior.Cascade);
        document.Property(x => x.StorageKey).HasMaxLength(200).IsRequired();
        document.Property(x => x.ContentType).HasMaxLength(50).IsRequired();
        document.HasIndex(x => x.StorageKey).IsUnique();
        var invitation = modelBuilder.Entity<CompanyInvitation>();
        invitation.HasKey(x => x.Id);
        invitation.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        invitation.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        invitation.Property(x => x.Role).HasMaxLength(20).IsRequired();
        invitation.Property(x => x.Status).HasMaxLength(20).IsRequired();
        invitation.Property(x => x.Version).IsConcurrencyToken();
        invitation.HasIndex(x => new { x.CompanyId, x.UserId }).IsUnique().HasFilter("\"Status\" = 'Pending'");
        invitation.ToTable(table =>
        {
            table.HasCheckConstraint("CK_CompanyInvitations_Role", "\"Role\" IN ('Administrator', 'Recruiter')");
            table.HasCheckConstraint("CK_CompanyInvitations_Status", "\"Status\" IN ('Pending', 'Accepted', 'Declined', 'Revoked')");
        });
        var onboarding = modelBuilder.Entity<AccountOnboarding>();
        onboarding.HasKey(x => x.UserId);
        onboarding.HasOne<IdentityUser>().WithOne().HasForeignKey<AccountOnboarding>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        onboarding.Property(x => x.IntendedUse).HasMaxLength(20).IsRequired();
        onboarding.Property(x => x.City).HasMaxLength(100).IsRequired();
        onboarding.Property(x => x.Version).IsConcurrencyToken();
        onboarding.ToTable(table => table.HasCheckConstraint("CK_AccountOnboarding_Use", "\"IntendedUse\" IN ('Professional', 'Company', 'Client')"));
        var media = modelBuilder.Entity<PortfolioMedia>();
        media.HasKey(x => x.Id);
        media.HasOne<PortfolioProject>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        media.Property(x => x.StorageKey).HasMaxLength(200).IsRequired();
        media.HasIndex(x => x.StorageKey).IsUnique();
        media.HasIndex(x => x.ProjectId).IsUnique().HasFilter("\"IsCover\" = TRUE");
        media.HasIndex(x => x.ProjectId, "IX_PortfolioMedia_ProjectId_All");
        media.Property(x => x.ContentType).HasMaxLength(50).IsRequired();
        media.Property(x => x.Caption).HasMaxLength(300).IsRequired();
        var deletion = modelBuilder.Entity<AccountDeletionRequest>();
        deletion.HasKey(x => x.Id);
        deletion.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        deletion.Property(x => x.Status).HasMaxLength(20).IsRequired();
        deletion.Property(x => x.Note).HasMaxLength(1000).IsRequired();
        deletion.Property(x => x.Version).IsConcurrencyToken();
        deletion.HasIndex(x => x.UserId).IsUnique().HasFilter("\"Status\" IN ('Pending', 'In Review')");
        deletion.ToTable(table => table.HasCheckConstraint("CK_AccountDeletionRequests_Status", "\"Status\" IN ('Pending', 'Cancelled', 'In Review')"));
        var notification = modelBuilder.Entity<Notification>();
        notification.HasKey(x => x.Id);
        notification.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        notification.Property(x => x.Message).HasMaxLength(250).IsRequired();
        notification.Property(x => x.Path).HasMaxLength(250).IsRequired();
        notification.HasIndex(x => new { x.UserId, x.CreatedAtUtc });
        var savedJob = modelBuilder.Entity<SavedJob>();
        savedJob.HasKey(x => new { x.UserId, x.JobId });
        savedJob.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        savedJob.HasOne<JobListing>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        var savedProfessional = modelBuilder.Entity<SavedProfessional>();
        savedProfessional.HasKey(x => new { x.UserId, x.ProfileId });
        savedProfessional.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        savedProfessional.HasOne<ProfessionalProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
        var savedCompany = modelBuilder.Entity<SavedCompany>();
        savedCompany.HasKey(x => new { x.UserId, x.CompanyId });
        savedCompany.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        savedCompany.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        var entry = modelBuilder.Entity<ProfileEntry>();
        entry.HasKey(x => x.Id);
        entry.HasOne<ProfessionalProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
        entry.Property(x => x.Kind).HasMaxLength(20).IsRequired();
        entry.Property(x => x.Title).HasMaxLength(160).IsRequired();
        entry.Property(x => x.Organisation).HasMaxLength(160).IsRequired();
        entry.Property(x => x.Description).HasMaxLength(2000).IsRequired();
        entry.Property(x => x.Version).IsConcurrencyToken();
        entry.ToTable(table => table.HasCheckConstraint("CK_ProfileEntries_Kind", "\"Kind\" IN ('Qualification', 'Certification', 'Registration', 'Experience', 'Skill', 'Software', 'Language')"));
        var verification = modelBuilder.Entity<VerificationRequest>();
        var decisionHistory = modelBuilder.Entity<VerificationDecisionHistory>();
        decisionHistory.HasKey(x => x.Id);
        decisionHistory.HasOne<VerificationRequest>().WithMany().HasForeignKey(x => x.VerificationRequestId).OnDelete(DeleteBehavior.Cascade);
        decisionHistory.Property(x => x.ActorUserId).HasMaxLength(450).IsRequired();
        decisionHistory.Property(x => x.Status).HasMaxLength(20).IsRequired();
        decisionHistory.Property(x => x.Note).HasMaxLength(1000).IsRequired();
        verification.HasKey(x => x.Id);
        verification.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        verification.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        verification.Property(x => x.Type).HasMaxLength(30).IsRequired();
        verification.Property(x => x.Status).HasMaxLength(20).IsRequired();
        verification.Property(x => x.RegistrationNumber).HasMaxLength(100).IsRequired();
        verification.Property(x => x.DecisionNote).HasMaxLength(1000).IsRequired();
        verification.Property(x => x.Version).IsConcurrencyToken();
        verification.HasIndex(x => new { x.UserId, x.Type }).IsUnique().HasFilter("\"Status\" IN ('Pending', 'Approved') AND \"CompanyId\" IS NULL");
        verification.HasIndex(x => new { x.CompanyId, x.Type }).IsUnique().HasFilter("\"Status\" IN ('Pending', 'Approved') AND \"CompanyId\" IS NOT NULL");
        verification.ToTable(table =>
        {
            table.HasCheckConstraint("CK_VerificationRequests_Type", "\"Type\" IN ('Identity', 'Professional', 'Company')");
            table.HasCheckConstraint("CK_VerificationRequests_Status", "\"Status\" IN ('Pending', 'Approved', 'Rejected', 'Revoked')");
            table.HasCheckConstraint("CK_VerificationRequests_Company", "(\"Type\" = 'Company' AND \"CompanyId\" IS NOT NULL) OR (\"Type\" <> 'Company' AND \"CompanyId\" IS NULL)");
            table.HasCheckConstraint("CK_VerificationRequests_Submitter", "\"UserId\" IS NOT NULL OR \"Type\" = 'Company'");
        });
        var project = modelBuilder.Entity<PortfolioProject>();
        project.HasKey(x => x.Id);
        var collaborator = modelBuilder.Entity<ProjectCollaborator>();
        collaborator.HasKey(x => x.Id);
        collaborator.HasOne<PortfolioProject>().WithMany().HasForeignKey(x => x.ProjectId).OnDelete(DeleteBehavior.Cascade);
        collaborator.Property(x => x.Name).HasMaxLength(160).IsRequired();
        collaborator.Property(x => x.Role).HasMaxLength(160).IsRequired();
        collaborator.Property(x => x.Version).IsConcurrencyToken();
        project.HasOne<ProfessionalProfile>().WithMany().HasForeignKey(x => x.ProfessionalProfileId).OnDelete(DeleteBehavior.Cascade);
        project.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        project.Property(x => x.Title).HasMaxLength(160).IsRequired();
        project.Property(x => x.Description).HasMaxLength(5000).IsRequired();
        project.Property(x => x.Location).HasMaxLength(160).IsRequired();
        project.Property(x => x.Category).HasMaxLength(100).IsRequired();
        project.Property(x => x.ProjectStatus).HasMaxLength(30);
        project.Property(x => x.Services).HasMaxLength(1000);
        project.Property(x => x.Collaborators).HasMaxLength(1000);
        project.Property(x => x.AreaSquareMetres).HasPrecision(14, 2);
        project.Property(x => x.Version).IsConcurrencyToken();
        project.ToTable(table => table.HasCheckConstraint("CK_PortfolioProjects_Owner", "((\"ProfessionalProfileId\" IS NOT NULL)::int + (\"CompanyId\" IS NOT NULL)::int) = 1"));
        var audit = modelBuilder.Entity<AuditLog>();
        audit.HasKey(x => x.Id);
        audit.Property(x => x.ActorUserId).HasMaxLength(450).IsRequired();
        audit.Property(x => x.Action).HasMaxLength(100).IsRequired();
        audit.Property(x => x.ResourceType).HasMaxLength(100).IsRequired();
        audit.Property(x => x.ResourceId).HasMaxLength(100).IsRequired();
        audit.Property(x => x.Detail).HasMaxLength(1000).IsRequired();
        audit.Property(x => x.Version).IsConcurrencyToken();
        audit.HasIndex(x => x.CreatedAtUtc);
        var company = modelBuilder.Entity<Company>();
        var companySpecialisation = modelBuilder.Entity<CompanySpecialisation>();
        companySpecialisation.HasKey(x => new { x.CompanyId, x.SpecialisationId });
        companySpecialisation.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        companySpecialisation.HasOne<Specialisation>().WithMany().HasForeignKey(x => x.SpecialisationId).OnDelete(DeleteBehavior.Restrict);
        var location = modelBuilder.Entity<CompanyLocation>();
        location.HasKey(x => x.Id);
        location.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        location.Property(x => x.City).HasMaxLength(100).IsRequired();
        location.Property(x => x.State).HasMaxLength(100).IsRequired();
        location.Property(x => x.Country).HasMaxLength(100).IsRequired();
        var enquiry = modelBuilder.Entity<ProjectEnquiry>();
        enquiry.HasKey(x => x.Id);
        enquiry.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.SenderUserId).OnDelete(DeleteBehavior.Restrict);
        enquiry.HasOne<ProfessionalProfile>().WithMany().HasForeignKey(x => x.ProfessionalProfileId).OnDelete(DeleteBehavior.Restrict);
        enquiry.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        enquiry.Property(x => x.Title).HasMaxLength(160).IsRequired();
        enquiry.Property(x => x.Description).HasMaxLength(5000).IsRequired();
        enquiry.Property(x => x.Location).HasMaxLength(160).IsRequired();
        enquiry.Property(x => x.ContactEmail).HasMaxLength(256).IsRequired();
        enquiry.Property(x => x.PreferredContactMethod).HasMaxLength(20);
        enquiry.Property(x => x.ContactPhone).HasMaxLength(30);
        enquiry.Property(x => x.ProjectType).HasMaxLength(100).IsRequired();
        enquiry.Property(x => x.BudgetRange).HasMaxLength(100).IsRequired();
        enquiry.Property(x => x.Timeline).HasMaxLength(100).IsRequired();
        enquiry.Property(x => x.Status).HasMaxLength(20).IsRequired();
        enquiry.Property(x => x.Version).IsConcurrencyToken();
        enquiry.ToTable(table =>
        {
            table.HasCheckConstraint("CK_ProjectEnquiries_Recipient", "(NOT \"RecipientRemoved\" AND ((\"ProfessionalProfileId\" IS NOT NULL)::int + (\"CompanyId\" IS NOT NULL)::int) = 1) OR (\"RecipientRemoved\" AND \"ProfessionalProfileId\" IS NULL AND \"CompanyId\" IS NULL AND \"Status\" = 'Closed')");
            table.HasCheckConstraint("CK_ProjectEnquiries_Status", "\"Status\" IN ('Submitted', 'Viewed', 'Responded', 'Accepted', 'Declined', 'Closed')");
        });
        var enquiryHistory = modelBuilder.Entity<EnquiryStatusHistory>();
        enquiryHistory.HasKey(x => x.Id);
        enquiryHistory.HasOne<ProjectEnquiry>().WithMany().HasForeignKey(x => x.EnquiryId).OnDelete(DeleteBehavior.Cascade);
        enquiryHistory.Property(x => x.Status).HasMaxLength(20).IsRequired();
        enquiryHistory.Property(x => x.ActorUserId).HasMaxLength(450).IsRequired();
        var job = modelBuilder.Entity<JobListing>();
        var jobSkill = modelBuilder.Entity<JobSkill>();
        jobSkill.HasKey(x => new { x.JobId, x.SkillId });
        jobSkill.HasOne<JobListing>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        jobSkill.HasOne<Skill>().WithMany().HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Restrict);
        var application = modelBuilder.Entity<JobApplication>();
        application.HasKey(x => x.Id);
        application.HasOne<JobListing>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        application.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        application.HasOne<ResumeDocument>().WithMany().HasForeignKey(x => x.ResumeDocumentId).OnDelete(DeleteBehavior.Restrict);
        application.HasIndex(x => new { x.JobId, x.UserId }).IsUnique().HasFilter("\"Status\" <> 'Withdrawn'");
        application.Property(x => x.Status).HasMaxLength(20).IsRequired();
        application.Property(x => x.CoverLetter).HasMaxLength(5000).IsRequired();
        application.Property(x => x.Version).IsConcurrencyToken();
        application.ToTable(table => table.HasCheckConstraint("CK_JobApplications_Status", "\"Status\" IN ('Submitted', 'Under Review', 'Shortlisted', 'Interview', 'Offered', 'Hired', 'Rejected', 'Withdrawn')"));
        var history = modelBuilder.Entity<ApplicationStatusHistory>();
        history.HasKey(x => x.Id);
        history.HasOne<JobApplication>().WithMany().HasForeignKey(x => x.ApplicationId).OnDelete(DeleteBehavior.Cascade);
        history.Property(x => x.Status).HasMaxLength(20).IsRequired();
        history.Property(x => x.ActorUserId).HasMaxLength(450).IsRequired();
        job.HasKey(x => x.Id);
        job.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        job.Property(x => x.Title).HasMaxLength(160).IsRequired();
        job.Property(x => x.Slug).HasMaxLength(100).IsRequired();
        job.HasIndex(x => x.Slug).IsUnique();
        job.Property(x => x.Description).HasMaxLength(10000).IsRequired();
        job.Property(x => x.RequiredQualifications).HasMaxLength(3000);
        job.Property(x => x.RequiredSkills).HasMaxLength(3000);
        job.Property(x => x.ApplicationInstructions).HasMaxLength(3000);
        job.Property(x => x.City).HasMaxLength(100).IsRequired();
        job.Property(x => x.CountryCode).HasMaxLength(2);
        job.Property(x => x.EmploymentType).HasMaxLength(20).IsRequired();
        job.Property(x => x.WorkArrangement).HasMaxLength(20).HasDefaultValue("On-site").IsRequired();
        job.HasOne<ProfessionalCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        job.Property(x => x.SalaryMin).HasPrecision(14, 2);
        job.Property(x => x.SalaryMax).HasPrecision(14, 2);
        job.Property(x => x.Version).IsConcurrencyToken();
        job.ToTable(table =>
        {
            table.HasCheckConstraint("CK_JobListings_EmploymentType", "\"EmploymentType\" IN ('Full-time', 'Part-time', 'Internship', 'Contract', 'Freelance')");
            table.HasCheckConstraint("CK_JobListings_WorkArrangement", "\"WorkArrangement\" IN ('On-site', 'Hybrid', 'Remote')");
            table.HasCheckConstraint("CK_JobListings_Experience", "(\"MinExperience\" IS NULL OR \"MinExperience\" BETWEEN 0 AND 80) AND (\"MaxExperience\" IS NULL OR \"MaxExperience\" BETWEEN 0 AND 80) AND (\"MinExperience\" IS NULL OR \"MaxExperience\" IS NULL OR \"MinExperience\" <= \"MaxExperience\")");
            table.HasCheckConstraint("CK_JobListings_Salary", "(\"SalaryMin\" IS NULL OR \"SalaryMin\" >= 0) AND (\"SalaryMax\" IS NULL OR \"SalaryMax\" >= 0) AND (\"SalaryMin\" IS NULL OR \"SalaryMax\" IS NULL OR \"SalaryMin\" <= \"SalaryMax\")");
        });
        company.HasKey(x => x.Id);
        company.Property(x => x.Name).HasMaxLength(160).IsRequired();
        company.Property(x => x.Slug).HasMaxLength(100).IsRequired();
        company.HasIndex(x => x.Slug).IsUnique();
        company.Property(x => x.City).HasMaxLength(100).IsRequired();
        company.Property(x => x.Description).HasMaxLength(3000).IsRequired();
        company.Property(x => x.CompanyType).HasMaxLength(100).IsRequired();
        company.Property(x => x.EmployeeRange).HasMaxLength(100).IsRequired();
        company.Property(x => x.Services).HasMaxLength(1000).IsRequired();
        company.Property(x => x.Website).HasMaxLength(500).IsRequired();
        company.Property(x => x.PublicEmail).HasMaxLength(256);
        company.Property(x => x.PublicPhone).HasMaxLength(30);
        company.Property(x => x.AcceptsEnquiries).HasDefaultValue(true);
        company.ToTable(table => table.HasCheckConstraint("CK_Companies_FoundedYear", "\"FoundedYear\" IS NULL OR \"FoundedYear\" BETWEEN 1800 AND 2100"));
        company.Property(x => x.Version).IsConcurrencyToken();
        var member = modelBuilder.Entity<CompanyMember>();
        member.ToTable(table => table.HasCheckConstraint("CK_CompanyMembers_Role", "\"Role\" IN ('Owner', 'Administrator', 'Recruiter')"));
        member.HasKey(x => new { x.CompanyId, x.UserId });
        member.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        member.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        member.Property(x => x.Role).HasMaxLength(20).IsRequired();
        var transfer = modelBuilder.Entity<CompanyOwnershipTransfer>();
        transfer.HasKey(x => x.Id);
        transfer.HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Cascade);
        transfer.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.FromUserId).OnDelete(DeleteBehavior.Restrict);
        transfer.HasOne<IdentityUser>().WithMany().HasForeignKey(x => x.ToUserId).OnDelete(DeleteBehavior.Restrict);
        transfer.Property(x => x.Status).HasMaxLength(20).IsRequired();
        transfer.Property(x => x.Version).IsConcurrencyToken();
        transfer.HasIndex(x => x.CompanyId).IsUnique().HasFilter("\"Status\" = 'Pending'");
        transfer.ToTable(table =>
        {
            table.HasCheckConstraint("CK_CompanyOwnershipTransfers_Status", "\"Status\" IN ('Pending', 'Accepted', 'Declined', 'Cancelled')");
            table.HasCheckConstraint("CK_CompanyOwnershipTransfers_PendingParticipants", "\"Status\" <> 'Pending' OR (\"FromUserId\" IS NOT NULL AND \"ToUserId\" IS NOT NULL)");
        });
        modelBuilder.Entity<IdentityUser>()
            .HasIndex(user => user.NormalizedEmail)
            .IsUnique()
            .HasFilter("\"NormalizedEmail\" IS NOT NULL");
        var profile = modelBuilder.Entity<ProfessionalProfile>();
        profile.HasQueryFilter(x => !AccountModerations.Any(m => m.UserId == x.UserId && m.IsSuspended));
        profile.HasKey(x => x.Id);
        var profileCategory = modelBuilder.Entity<ProfileCategory>();
        profileCategory.HasKey(x => new { x.ProfileId, x.CategoryId });
        profileCategory.HasOne<ProfessionalProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
        profileCategory.HasOne<ProfessionalCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        profile.Property(x => x.Website).HasMaxLength(500);
        profile.Property(x => x.AcceptsEnquiries).HasDefaultValue(true);
        profile.Property(x => x.PreferredEnquiryContact).HasMaxLength(10).HasDefaultValue("Any");
        profile.HasIndex(x => x.UserId).IsUnique();
        profile.HasIndex(x => new { x.IsPublished, x.FullName, x.Id });
        profile.HasOne<IdentityUser>().WithOne().HasForeignKey<ProfessionalProfile>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        profile.HasOne<ProfessionalCategory>().WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        profile.Property(x => x.FullName).HasMaxLength(120).IsRequired();
        profile.Property(x => x.Slug).HasMaxLength(100).IsRequired();
        profile.HasIndex(x => x.Slug).IsUnique();
        profile.Property(x => x.Headline).HasMaxLength(160).IsRequired();
        profile.Property(x => x.City).HasMaxLength(100).IsRequired();
        profile.Property(x => x.State).HasMaxLength(100).IsRequired();
        profile.Property(x => x.Country).HasMaxLength(100).IsRequired();
        profile.ToTable(table => table.HasCheckConstraint("CK_ProfessionalProfiles_Experience", "\"YearsExperience\" IS NULL OR (\"YearsExperience\" >= 0 AND \"YearsExperience\" <= 80)"));
        profile.Property(x => x.Biography).HasMaxLength(3000).IsRequired();
        profile.Property(x => x.Version).IsConcurrencyToken();
        var category = modelBuilder.Entity<ProfessionalCategory>();
        category.HasKey(x => x.Id);
        category.Property(x => x.Name).HasMaxLength(100).IsRequired();
        category.Property(x => x.Slug).HasMaxLength(100).IsRequired();
        category.HasIndex(x => x.Slug).IsUnique();
        category.HasData(
            new ProfessionalCategory { Id = Guid.Parse("e2989000-8e28-47b4-9000-000000000001"), Name = "Architects", Slug = "architects" },
            new ProfessionalCategory { Id = Guid.Parse("e2989000-8e28-47b4-9000-000000000002"), Name = "Interior Designers", Slug = "interior-designers" },
            new ProfessionalCategory { Id = Guid.Parse("e2989000-8e28-47b4-9000-000000000003"), Name = "Civil Engineers", Slug = "civil-engineers" },
            new ProfessionalCategory { Id = Guid.Parse("e2989000-8e28-47b4-9000-000000000004"), Name = "Structural Engineers", Slug = "structural-engineers" },
            new ProfessionalCategory { Id = Guid.Parse("e2989000-8e28-47b4-9000-000000000005"), Name = "Contractors", Slug = "contractors" },
            new ProfessionalCategory { Id = Guid.Parse("e2989000-8e28-47b4-9000-000000000006"), Name = "Landscape Architects", Slug = "landscape-architects" },
            new ProfessionalCategory { Id = Guid.Parse("e2989000-8e28-47b4-9000-000000000007"), Name = "Urban Planners", Slug = "urban-planners" });
    }
}

public sealed class Company
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public required string City { get; set; }
    public required string Description { get; set; }
    public string CompanyType { get; set; } = "";
    public int? FoundedYear { get; set; }
    public string EmployeeRange { get; set; } = "";
    public string Services { get; set; } = "";
    public string Website { get; set; } = "";
    public string? PublicEmail { get; set; }
    public string? PublicPhone { get; set; }
    public bool AcceptsEnquiries { get; set; } = true;
    public bool IsPublished { get; set; }
    public bool IsSuppressed { get; set; }
    public Guid Version { get; set; }
}
public sealed class CompanyLocation
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public required string City { get; set; }
    public required string State { get; set; }
    public required string Country { get; set; }
}
public sealed class BrandImage
{
    public Guid Id { get; set; }
    public Guid? ProfessionalProfileId { get; set; }
    public Guid? CompanyId { get; set; }
    public required string Kind { get; set; }
    public required string StorageKey { get; set; }
    public required string ContentType { get; set; }
    public Guid Version { get; set; }
}

public sealed class JobListing
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public required string Title { get; set; }
    public required string Slug { get; set; }
    public required string Description { get; set; }
    public required string City { get; set; }
    public required string EmploymentType { get; set; }
    public string? CountryCode { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public bool HasUnknownPublicationHistory { get; set; }
    public required string WorkArrangement { get; set; }
    public Guid? CategoryId { get; set; }
    public int? MinExperience { get; set; }
    public int? MaxExperience { get; set; }
    public decimal? SalaryMin { get; set; }
    public decimal? SalaryMax { get; set; }
    public bool SalaryVisible { get; set; }
    public DateOnly? ApplicationDeadline { get; set; }
    public string? RequiredQualifications { get; set; }
    public string? RequiredSkills { get; set; }
    public string? ApplicationInstructions { get; set; }
    public int? Openings { get; set; }
    public bool IsPublished { get; set; }
    public bool IsSuppressed { get; set; }
    public Guid Version { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class JobApplication
{
    public Guid Id { get; set; }
    public Guid JobId { get; set; }
    public string? UserId { get; set; }
    public required string Status { get; set; }
    public required string CoverLetter { get; set; }
    public Guid? ResumeDocumentId { get; set; }
    public bool ShareProfileWithEmployer { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Guid Version { get; set; }
    public bool RetentionHeld { get; set; }
}

public sealed class JobSkill
{
    public Guid JobId { get; set; }
    public Guid SkillId { get; set; }
}

public sealed class ApplicationStatusHistory
{
    public Guid Id { get; set; }
    public Guid ApplicationId { get; set; }
    public required string Status { get; set; }
    public required string ActorUserId { get; set; }
    public DateTime ChangedAtUtc { get; set; }
}

public sealed class ProjectEnquiry
{
    public Guid Id { get; set; }
    public string? SenderUserId { get; set; }
    public bool RecipientRemoved { get; set; }
    public Guid? ProfessionalProfileId { get; set; }
    public Guid? CompanyId { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public required string Location { get; set; }
    public required string ContactEmail { get; set; }
    public string? PreferredContactMethod { get; set; }
    public string? ContactPhone { get; set; }
    public required string ProjectType { get; set; }
    public required string BudgetRange { get; set; }
    public required string Timeline { get; set; }
    public required string Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Guid Version { get; set; }
    public bool RetentionHeld { get; set; }
}

public sealed class EnquiryStatusHistory
{
    public Guid Id { get; set; }
    public Guid EnquiryId { get; set; }
    public required string Status { get; set; }
    public required string ActorUserId { get; set; }
    public DateTime ChangedAtUtc { get; set; }
}

public sealed class AuditLog
{
    public Guid Id { get; set; }
    public required string ActorUserId { get; set; }
    public required string Action { get; set; }
    public required string ResourceType { get; set; }
    public required string ResourceId { get; set; }
    public string Detail { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public bool RetentionHeld { get; set; }
    public Guid Version { get; set; } = Guid.NewGuid();
}

public sealed class PortfolioProject
{
    public Guid Id { get; set; }
    public Guid? ProfessionalProfileId { get; set; }
    public Guid? CompanyId { get; set; }
    public required string Title { get; set; }
    public required string Description { get; set; }
    public required string Location { get; set; }
    public required string Category { get; set; }
    public int? CompletionYear { get; set; }
    public string? ProjectStatus { get; set; }
    public string? Services { get; set; }
    public string? Collaborators { get; set; }
    public decimal? AreaSquareMetres { get; set; }
    public bool IsPublished { get; set; }
    public bool IsSuppressed { get; set; }
    public Guid Version { get; set; }
}

public sealed class ProjectCollaborator
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string Name { get; set; }
    public required string Role { get; set; }
    public Guid Version { get; set; }
}

public sealed class VerificationRequest
{
    public Guid Id { get; set; }
    public string? UserId { get; set; }
    public Guid? CompanyId { get; set; }
    public required string Type { get; set; }
    public required string Status { get; set; }
    public required string RegistrationNumber { get; set; }
    public required string DecisionNote { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? DecidedAtUtc { get; set; }
    public bool RetentionHeld { get; set; }
    public Guid Version { get; set; }
}
public sealed class VerificationDecisionHistory
{
    public Guid Id { get; set; }
    public Guid VerificationRequestId { get; set; }
    public required string ActorUserId { get; set; }
    public required string Status { get; set; }
    public required string Note { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class ProfileEntry
{
    public Guid Id { get; set; }
    public Guid ProfileId { get; set; }
    public required string Kind { get; set; }
    public required string Title { get; set; }
    public required string Organisation { get; set; }
    public required string Description { get; set; }
    public int? StartYear { get; set; }
    public int? EndYear { get; set; }
    public Guid Version { get; set; }
}

public sealed class SavedJob { public required string UserId { get; set; } public Guid JobId { get; set; } public DateTime CreatedAtUtc { get; set; } }
public sealed class SavedProfessional { public required string UserId { get; set; } public Guid ProfileId { get; set; } public DateTime CreatedAtUtc { get; set; } }
public sealed class SavedCompany { public required string UserId { get; set; } public Guid CompanyId { get; set; } public DateTime CreatedAtUtc { get; set; } }
public sealed class Notification
{
    public Guid Id { get; set; }
    public required string UserId { get; set; }
    public required string Message { get; set; }
    public required string Path { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public bool IsRead { get; set; }
}
public sealed class AccountRetentionHold
{
    public required string UserId { get; set; }
    public Guid Version { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}

public sealed class AccountDeletionRequest
{
    public Guid Id { get; set; }
    public required string UserId { get; set; }
    public required string Status { get; set; }
    public required string Note { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Guid Version { get; set; }
    public bool JournalReplay { get; set; }
}
public sealed class PortfolioMedia
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public required string StorageKey { get; set; }
    public required string ContentType { get; set; }
    public required string Caption { get; set; }
    public bool IsCover { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
public sealed class AccountOnboarding
{
    public required string UserId { get; set; }
    public required string IntendedUse { get; set; }
    public required string City { get; set; }
    public bool IsComplete { get; set; }
    public Guid Version { get; set; }
}
public sealed class CompanyInvitation
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public required string UserId { get; set; }
    public required string Role { get; set; }
    public required string Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Guid Version { get; set; }
}
public sealed class VerificationDocument
{
    public Guid Id { get; set; }
    public Guid VerificationRequestId { get; set; }
    public required string StorageKey { get; set; }
    public required string ContentType { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
public sealed class ContentReport
{
    public Guid Id { get; set; }
    public string? ReporterUserId { get; set; }
    public required string ResourceType { get; set; }
    public Guid ResourceId { get; set; }
    public required string Reason { get; set; }
    public required string Status { get; set; }
    public required string ResolutionNote { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Guid Version { get; set; }
}
public sealed class ResumeDocument
{
    public Guid Id { get; set; }
    public required string UserId { get; set; }
    public required string StorageKey { get; set; }
    public required string DisplayName { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
public sealed class AccountModeration
{
    public required string UserId { get; set; }
    public bool IsSuspended { get; set; }
    public required string Reason { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public Guid Version { get; set; }
}
public sealed class Specialisation { public Guid Id { get; set; } public Guid CategoryId { get; set; } public required string Name { get; set; } public bool IsActive { get; set; } = true; }
public sealed class Skill { public Guid Id { get; set; } public required string Name { get; set; } public bool IsActive { get; set; } = true; }
public sealed class ProfileSpecialisation { public Guid ProfileId { get; set; } public Guid SpecialisationId { get; set; } }
public sealed class ProfileSkill { public Guid ProfileId { get; set; } public Guid SkillId { get; set; } }
public sealed class StorageDeletion
{
    public Guid Id { get; set; }
    public required string StorageKey { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int Attempts { get; set; }
    public Guid? DeletionRequestId { get; set; }
    public Guid? VerificationRequestId { get; set; }
    public string? OwnerUserId { get; set; }
}
public sealed class DeletionCleanupReceipt
{
    public Guid RequestId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int FilesScheduled { get; set; }
    public int UploadsAssociated { get; set; }
}
public sealed class StorageUploadIntent
{
    public Guid Id { get; set; }
    public required string StorageKey { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int Attempts { get; set; }
    public string? OwnerUserId { get; set; }
    public Guid? DeletionRequestId { get; set; }
}

public sealed class CompanyMember
{
    public Guid CompanyId { get; set; }
    public required string UserId { get; set; }
    public required string Role { get; set; }
}

public sealed class CompanySpecialisation
{
    public Guid CompanyId { get; set; }
    public Guid SpecialisationId { get; set; }
}

public sealed class CompanyOwnershipTransfer
{
    public Guid Id { get; set; }
    public Guid CompanyId { get; set; }
    public string? FromUserId { get; set; }
    public string? ToUserId { get; set; }
    public required string Status { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public Guid Version { get; set; }
}

public sealed class ProfessionalProfile
{
    public Guid Id { get; set; }
    public required string UserId { get; set; }
    public Guid CategoryId { get; set; }
    public required string FullName { get; set; }
    public required string Slug { get; set; }
    public required string Headline { get; set; }
    public required string City { get; set; }
    public required string State { get; set; }
    public required string Country { get; set; }
    public int? YearsExperience { get; set; }
    public bool EmploymentAvailable { get; set; }
    public bool FreelanceAvailable { get; set; }
    public bool ProjectAvailable { get; set; }
    public bool AcceptsEnquiries { get; set; } = true;
    public string PreferredEnquiryContact { get; set; } = "Any";
    public required string Biography { get; set; }
    public string? Website { get; set; }
    public bool IsPublished { get; set; }
    public bool IsSuppressed { get; set; }
    public Guid Version { get; set; }
}

public sealed class ProfessionalCategory
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ProfileCategory
{
    public Guid ProfileId { get; set; }
    public Guid CategoryId { get; set; }
}
