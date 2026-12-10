using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.Linq;
using System.Text.Json;
using Unity.Flex.EntityFrameworkCore;
using Unity.GrantManager.ApplicantProfile;
using Unity.GrantManager.ApplicationForms;
using Unity.GrantManager.Applications;
using Unity.GrantManager.Assessments;
using Unity.GrantManager.Comments;
using Unity.GrantManager.Contacts;
using Unity.GrantManager.GlobalTag;
using Unity.GrantManager.GrantApplications;
using Unity.GrantManager.Identity;
using Unity.GrantManager.Intakes;
using Unity.GrantManager.Notifications;
using Unity.Notifications.EntityFrameworkCore;
using Unity.Notifications.Templates;
using Unity.Payments.EntityFrameworkCore;
using Unity.Reporting.EntityFrameworkCore;
using Volo.Abp.Data;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Unity.GrantManager.EntityFrameworkCore
{
    [ConnectionStringName(GrantManagerConsts.DefaultTenantConnectionStringName)]
    public class GrantTenantDbContext(DbContextOptions<GrantTenantDbContext> options) : AbpDbContext<GrantTenantDbContext>(options)
    {
        #region Domain Entities
        public DbSet<Intake> Intakes { get; set; }
        public DbSet<ApplicationForm> ApplicationForms { get; set; }
        public DbSet<ApplicationFormVersion> ApplicationFormVersions { get; set; }
        public DbSet<GenerationReview> GenerationReviews { get; set; }
        public DbSet<Applicant> Applicants { get; set; }
        public DbSet<ApplicantMergeOperation> ApplicantMergeOperations { get; set; }
        public DbSet<ApplicantMergeApplicationChange> ApplicantMergeApplicationChanges { get; set; }
        public DbSet<Application> Applications { get; set; }
        public DbSet<ApplicationScoresheetAnswers> ApplicationScoresheetAnswers { get; set; }
        public DbSet<ApplicationStatus> ApplicationStatuses { get; set; }
        public DbSet<ApplicationAssignment> ApplicationUserAssignments { get; set; }
        public DbSet<ApplicationChefsFileAttachment> ApplicationChefsFileAttachments { get; set; }
        public DbSet<ApplicationComment> ApplicationComments { get; set; }
        public DbSet<Assessment> Assessments { get; set; }
        public DbSet<AssessmentComment> AssessmentComments { get; set; }
        public DbSet<Person> Persons { get; set; }
        public DbSet<ApplicantAddress> ApplicantAddresses { get; set; }
        public DbSet<ApplicationTags> ApplicationTags { get; set; }
        public DbSet<ApplicantAgent> ApplicantAgents { get; set; }
        public DbSet<ApplicantComment> ApplicantComments { get; set; }
        public DbSet<ApplicantAttachment> ApplicantAttachments { get; set; }
        public DbSet<ApplicationAttachment> ApplicationAttachments { get; set; }
        public DbSet<ApplicationFormSubmission> ApplicationFormSubmissions { get; set; }
        public DbSet<AssessmentAttachment> AssessmentAttachments { get; set; }
        public DbSet<ApplicationContact> ApplicationContacts { get; set; }
        public DbSet<ApplicationLink> ApplicationLinks { get; set; }
        public DbSet<Tag> Tags { get; set; }
        public DbSet<Contact> Contacts { get; set; }
        public DbSet<ContactLink> ContactLinks { get; set; }
        public DbSet<FundingHistory> FundingHistories { get; set; }
        public DbSet<IssueTracking> IssueTrackings { get; set; }
        public DbSet<AuditHistory> AuditHistories { get; set; }
        public DbSet<ReportsHistory> ReportsHistories { get; set; }
        public DbSet<ScheduledNotification> ScheduledNotifications { get; set; }
        public DbSet<ScheduledNotificationTracking> ScheduledNotificationTrackings { get; set; }

        #endregion

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // ExternalLinksConfig is mapped as a JSON-serialized scalar via HasConversion below,
            // not as an owned/entity type, so exclude it (and its nested ExternalLink type) from
            // convention-based entity discovery.
            modelBuilder.Ignore<ExternalLinksConfig>();
            modelBuilder.Ignore<ExternalLink>();

            modelBuilder.ConfigureApplicantMerges();

            modelBuilder.Entity<Person>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "Persons",
                    GrantManagerConsts.DbSchema);
                b.ConfigureByConvention();
                b.HasIndex(x => x.OidcSub);
                b.HasIndex(x => x.TenantId);
            });

            modelBuilder.Entity<Applicant>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "Applicants",
                    GrantManagerConsts.DbSchema);
                b.ConfigureByConvention();
                b.Property(x => x.ApplicantName)
                    .IsRequired()
                    .HasMaxLength(600);

                b.HasIndex(x => x.ApplicantName);
                b.HasIndex(x => x.TenantId);
                b.HasIndex(x => new { x.TenantId, x.IsDeleted, x.CreationTime }).HasFilter("\"IsDeleted\" = false");
                b.HasIndex(x => x.UnityApplicantId);
                b.HasIndex(x => x.OrgName);
                b.HasIndex(x => x.OrgNumber);
                b.HasIndex(x => x.Status);
                b.HasIndex(x => x.SupplierId);

                b.HasMany<ApplicantAddress>()
                    .WithOne(s => s.Applicant)
                    .HasForeignKey(x => x.ApplicantId)
                    .OnDelete(DeleteBehavior.NoAction);

                // FYE is updated through the compute_applicants_fiscal_year_end() trigger
                var fyeProp = b.Property(x => x.FiscalYearEnd)
                    .HasColumnType("date")
                    .ValueGeneratedOnAddOrUpdate();
                fyeProp.Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
            });

            modelBuilder.Entity<Intake>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "Intakes",
                    GrantManagerConsts.DbSchema);

                b.ConfigureByConvention(); //auto configure for the base class props
                b.Property(x => x.IntakeName).IsRequired().HasMaxLength(255);
            });

            modelBuilder.Entity<ApplicationForm>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicationForms",
                    GrantManagerConsts.DbSchema);

                b.ConfigureByConvention(); //auto configure for the base class props
                b.Property(x => x.ApplicationFormName).IsRequired().HasMaxLength(255);
                b.Property(x => x.IsHiddenFromList).IsRequired().HasDefaultValue(false);
                // Mapped as a JSON-serialized scalar (rather than EF's native JSON complex-type
                // support) because that feature is relational-only and breaks under the
                // EFCore.InMemory provider used by Unity.GrantManager.Web.Tests.
                b.Property(x => x.ExternalLinksConfig)
                    .HasColumnName("ExternalLinks")
                    .HasColumnType("jsonb")
                    .IsRequired()
                    .HasConversion(
                        config => JsonSerializer.Serialize(config, (JsonSerializerOptions?)null),
                        json => JsonSerializer.Deserialize<ExternalLinksConfig>(json, (JsonSerializerOptions?)null)!,
                        new ValueComparer<ExternalLinksConfig>(
                            (left, right) => JsonSerializer.Serialize(left, (JsonSerializerOptions?)null) == JsonSerializer.Serialize(right, (JsonSerializerOptions?)null),
                            config => JsonSerializer.Serialize(config, (JsonSerializerOptions?)null).GetHashCode(),
                            config => JsonSerializer.Deserialize<ExternalLinksConfig>(JsonSerializer.Serialize(config, (JsonSerializerOptions?)null), (JsonSerializerOptions?)null)!));

                b.HasOne<Intake>().WithMany().HasForeignKey(x => x.IntakeId).IsRequired();

                b.HasOne<ApplicationForm>()
                    .WithMany()
                    .HasForeignKey(x => x.ParentFormId)
                    .IsRequired(false)
                    .OnDelete(DeleteBehavior.NoAction);

                b.HasIndex(x => new { x.TenantId, x.IsDeleted }).HasFilter("\"IsDeleted\" = false");
            });

            modelBuilder.Entity<ApplicationFormVersion>(b =>
            {
                b.ToTable(GrantManagerConsts.DbTablePrefix + "ApplicationFormVersion",
                    GrantManagerConsts.DbSchema);

                b.ConfigureByConvention(); //auto configure for the base class props
                b.HasOne<ApplicationForm>().WithMany().HasForeignKey(x => x.ApplicationFormId).IsRequired();
                b.Property(x => x.FormSchema).HasColumnType("jsonb");
            });

            modelBuilder.Entity<GenerationReview>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "GenerationReviews", "AI");
                b.ConfigureByConvention();
                b.Property(x => x.Operation).IsRequired();
                b.Property(x => x.Status).HasConversion<string>().IsRequired();
                b.Property(x => x.ReviewData).HasColumnType("jsonb").IsRequired();
                b.HasIndex(x => new { x.Operation, x.ContextId, x.Sequence }).IsUnique();
            });

            modelBuilder.Entity<ApplicationScoresheetAnswers>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicationScoresheetAnswers", "AI");
                b.ConfigureByConvention();
                b.Property(x => x.Answers).HasColumnType("jsonb").IsRequired();
                b.HasIndex(x => x.ApplicationId).IsUnique();
            });

            modelBuilder.Entity<ApplicationStatus>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicationStatuses",
                    GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();
                b.Property(x => x.StatusCode)
                    .IsRequired()
                    .HasMaxLength(250)
                    .HasConversion(new EnumToStringConverter<GrantApplicationState>());
                b.HasIndex(x => x.StatusCode).IsUnique();
            });

            modelBuilder.Entity<Application>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "Applications",
                    GrantManagerConsts.DbSchema);

                b.ConfigureByConvention(); //auto configure for the base class props
                b.Property(x => x.ProjectName).IsRequired().HasMaxLength(255);
                b.Property(x => x.Payload).HasColumnType("jsonb");
                b.HasOne(a => a.ApplicationForm).WithMany().HasForeignKey(x => x.ApplicationFormId).IsRequired().OnDelete(DeleteBehavior.NoAction);
                b.HasOne(a => a.Applicant).WithMany().HasForeignKey(x => x.ApplicantId).IsRequired().OnDelete(DeleteBehavior.NoAction);
                b.HasOne(a => a.Owner).WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.NoAction);
                b.HasMany(a => a.ApplicationAssignments).WithOne(s => s.Application).HasForeignKey(x => x.ApplicationId).IsRequired().OnDelete(DeleteBehavior.NoAction);
                b.HasMany(a => a.ApplicationTags).WithOne(s => s.Application).HasForeignKey(x => x.ApplicationId).IsRequired().OnDelete(DeleteBehavior.NoAction);
                b.HasMany(a => a.Assessments).WithOne(s => s.Application).HasForeignKey(x => x.ApplicationId).OnDelete(DeleteBehavior.NoAction);
                b.HasOne(a => a.ApplicantAgent).WithOne(s => s.Application);

                b.HasOne(a => a.ApplicationStatus)
                    .WithMany(s => s.Applications)
                    .HasForeignKey(x => x.ApplicationStatusId)
                    .IsRequired();

                b.HasIndex(x => new { x.TenantId, x.SubmissionDate }).HasFilter("\"IsDeleted\" = false");
                b.HasIndex(x => x.ReferenceNo);
            });

            modelBuilder.Entity<ApplicantAddress>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicantAddresses", GrantManagerConsts.DbSchema);
                b.ConfigureByConvention(); //auto configure for the base class props                

                b.HasOne(x => x.Applicant)
                    .WithMany(s => s.ApplicantAddresses)
                    .HasForeignKey(s => s.ApplicantId)
                    .IsRequired();

                b.HasOne(x => x.Application)
                    .WithMany(a => a.ApplicantAddresses)
                    .HasForeignKey(s => s.ApplicationId)
                    .IsRequired(false);
            });

            modelBuilder.Entity<ApplicantAgent>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicantAgents",
                    GrantManagerConsts.DbSchema);

                b.ConfigureByConvention(); //auto configure for the base class props
                b.HasOne<Applicant>().WithMany().HasForeignKey(x => x.ApplicantId).IsRequired();
                b.HasIndex(x => new { x.TenantId, x.ApplicationId });
            });

            modelBuilder.Entity<ApplicantComment>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicantComments", GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();
                b.HasOne<Applicant>().WithMany().HasForeignKey(x => x.ApplicantId).IsRequired();

                b.HasOne<Person>()
                   .WithMany()
                   .HasPrincipalKey(x => x.Id)
                   .HasForeignKey(x => x.CommenterId);
            });

            modelBuilder.Entity<ApplicationFormSubmission>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicationFormSubmissions",
                    GrantManagerConsts.DbSchema);

                b.ConfigureByConvention(); //auto configure for the base class props                             
                b.HasOne<Applicant>().WithMany().HasForeignKey(x => x.ApplicantId).IsRequired();
                b.HasOne<ApplicationForm>().WithMany().HasForeignKey(x => x.ApplicationFormId).IsRequired();
            });

            modelBuilder.Entity<ApplicationComment>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicationComments", GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();
                b.HasOne<Application>().WithMany().HasForeignKey(x => x.ApplicationId).IsRequired();

                b.HasOne<Person>()
                   .WithMany()
                   .HasPrincipalKey(x => x.Id)
                   .HasForeignKey(x => x.CommenterId);
            });

            modelBuilder.Entity<ApplicantAttachment>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicantAttachments", GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();
                b.HasOne<Applicant>().WithMany().HasForeignKey(x => x.ApplicantId).IsRequired();
            });

            modelBuilder.Entity<ApplicationAttachment>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicationAttachments", GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();
                b.HasOne<Application>().WithMany().HasForeignKey(x => x.ApplicationId).IsRequired();
            });

            modelBuilder.Entity<ApplicationChefsFileAttachment>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicationChefsFileAttachments", GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();
                b.HasOne<Application>().WithMany().HasForeignKey(x => x.ApplicationId).IsRequired();
            });

            modelBuilder.Entity<Assessment>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "Assessments", GrantManagerConsts.DbSchema);
                b.ConfigureByConvention();

                b.HasOne<Person>()
                    .WithMany()
                    .HasPrincipalKey(x => x.Id)
                    .HasForeignKey(x => x.AssessorId)
                    .IsRequired()
                    .OnDelete(DeleteBehavior.NoAction);

                b.Property(x => x.Status)
                    .IsRequired()
                    .HasMaxLength(50)
                    .HasConversion(new EnumToStringConverter<AssessmentState>());
            });

            modelBuilder.Entity<AssessmentAttachment>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "AssessmentAttachments", GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();
                b.HasOne<Assessment>().WithMany().HasForeignKey(x => x.AssessmentId).IsRequired();
            });

            modelBuilder.Entity<AssessmentComment>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "AssessmentComments", GrantManagerConsts.DbSchema);
                b.HasOne<Assessment>().WithMany().HasForeignKey(x => x.AssessmentId).IsRequired();

                b.HasOne<Person>()
                    .WithMany()
                    .HasPrincipalKey(x => x.Id)
                    .HasForeignKey(x => x.CommenterId);
            });

            modelBuilder.Entity<ApplicationAssignment>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicationAssignments",
                    GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();
                b.HasIndex(x => new { x.TenantId, x.ApplicationId });
            });

            modelBuilder.Entity<ApplicationTags>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicationTags",
                    GrantManagerConsts.DbSchema);
                b.ConfigureByConvention();
                b.HasOne(x => x.Tag)
                 .WithMany() 
                 .HasForeignKey(x => x.TagId)
                 .IsRequired()
                 .OnDelete(DeleteBehavior.NoAction);
                b.HasIndex(x => new { x.TenantId, x.ApplicationId });
            });

            modelBuilder.Entity<ApplicationContact>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicationContact",
                    GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();
                b.Property(x => x.ContactName).HasColumnName("ContactFullName");
                b.HasOne<Application>().WithMany(a => a.ApplicationContacts).HasForeignKey(x => x.ApplicationId).IsRequired();
                b.HasIndex(x => new { x.ApplicationId, x.ContactType });

            });

            modelBuilder.Entity<ApplicationLink>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ApplicationLinks",
                    GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();
                b.HasOne<Application>()
                    .WithMany(a => a.ApplicationLinks)
                    .HasForeignKey(x => x.ApplicationId)
                    .IsRequired();
                
                b.Property(x => x.LinkType)
                    .IsRequired()
                    .HasDefaultValue(ApplicationLinkType.Related)
                    .HasConversion(new EnumToStringConverter<ApplicationLinkType>());
                b.HasIndex(x => new { x.TenantId, x.ApplicationId });
            });

            modelBuilder.Entity<Tag>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "Tags", GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();


            });

            modelBuilder.Entity<Contact>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "Contacts",
                    GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();

                b.Property(x => x.Name).IsRequired().HasMaxLength(255);
                b.Property(x => x.Email).HasMaxLength(255);
                b.Property(x => x.Title).HasMaxLength(255);
                b.Property(x => x.HomePhoneNumber).HasMaxLength(50);
                b.Property(x => x.MobilePhoneNumber).HasMaxLength(50);
                b.Property(x => x.WorkPhoneNumber).HasMaxLength(50);
                b.Property(x => x.WorkPhoneExtension).HasMaxLength(50);
            });

            modelBuilder.Entity<ContactLink>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ContactLinks",
                    GrantManagerConsts.DbSchema);

                b.ConfigureByConvention();

                b.HasOne<Contact>().WithMany().HasForeignKey(x => x.ContactId).IsRequired();

                b.Property(x => x.RelatedEntityType).IsRequired().HasMaxLength(100);
                b.Property(x => x.Role).HasMaxLength(100);

                b.HasIndex(x => new { x.ContactId, x.RelatedEntityType, x.RelatedEntityId });
                b.HasIndex(x => new { x.RelatedEntityType, x.RelatedEntityId });
            });

            modelBuilder.Entity<FundingHistory>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "FundingHistories", GrantManagerConsts.DbSchema);
                b.ConfigureByConvention();
                b.HasOne<Applicant>().WithMany().HasForeignKey(x => x.ApplicantId).IsRequired(false);
            });

            modelBuilder.Entity<IssueTracking>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "IssueTrackings", GrantManagerConsts.DbSchema);
                b.ConfigureByConvention();
                b.HasOne<Applicant>().WithMany().HasForeignKey(x => x.ApplicantId).IsRequired(false);
            });

            modelBuilder.Entity<AuditHistory>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "AuditHistories", GrantManagerConsts.DbSchema);
                b.ConfigureByConvention();
                b.HasOne<Applicant>().WithMany().HasForeignKey(x => x.ApplicantId).IsRequired(false);
                b.Property(x => x.AuditStatus)
                    .HasConversion(new EnumToStringConverter<AuditHistoryStatus>());
            });

            modelBuilder.Entity<ReportsHistory>(b =>
            {
                b.ToTable(GrantManagerConsts.TenantTablePrefix + "ReportsHistories", GrantManagerConsts.DbSchema);
                b.ConfigureByConvention();
                b.HasOne<Applicant>().WithMany().HasForeignKey(x => x.ApplicantId).IsRequired(false);
            });

            modelBuilder.Entity<ScheduledNotification>(b =>
            {
                b.ToTable("ScheduledNotifications", "Notifications");
                b.ConfigureByConvention();
                b.HasKey(x => x.Id);
                b.Property(x => x.FormId).IsRequired();
                b.Property(x => x.EmailTemplateId).IsRequired();
                b.Property(x => x.TriggerType).IsRequired().HasMaxLength(64);
                b.Property(x => x.Module).HasMaxLength(64);
                b.Property(x => x.TriggerDetail).HasMaxLength(1000);
                b.Property(x => x.EventType).HasMaxLength(128);
                b.Property(x => x.ApplicationStatus).HasMaxLength(128);
                b.Property(x => x.ApplicationStatusIds).HasMaxLength(2048);
                b.Property(x => x.DateField).HasMaxLength(128);
                b.Property(x => x.TenantId).HasColumnName("TenantId");
                b.HasIndex(x => x.TenantId);
                b.HasIndex(x => x.EmailTemplateId);
                // Foreign key constraint prevents concurrent template deletion races.
                b.HasOne<EmailTemplate>().WithMany().HasForeignKey(x => x.EmailTemplateId).IsRequired().OnDelete(DeleteBehavior.Restrict);
                b.TryConfigureExtraProperties();    
            });

            modelBuilder.Entity<ScheduledNotificationTracking>(b =>
            {
                b.ToTable("ScheduledNotificationTracking", "Notifications");
                b.ConfigureByConvention();
                b.HasKey(x => x.Id);
                b.Property(x => x.ApplicationId).IsRequired();
                b.Property(x => x.ScheduledNotificationId).IsRequired();
                b.Property(x => x.DateField).IsRequired().HasMaxLength(50);
                b.HasIndex(x => x.ApplicationId);
                b.HasIndex(x => x.ScheduledNotificationId);
                b.HasIndex(x => x.CreationTime);
                b.HasIndex([nameof(ScheduledNotificationTracking.ApplicationId), nameof(ScheduledNotificationTracking.ScheduledNotificationId), nameof(ScheduledNotificationTracking.DateField), nameof(ScheduledNotificationTracking.TriggerDate)]).IsUnique();
                b.HasOne<Application>().WithMany().HasForeignKey(x => x.ApplicationId).IsRequired().OnDelete(DeleteBehavior.Cascade);
                b.HasOne<ScheduledNotification>().WithMany().HasForeignKey(x => x.ScheduledNotificationId).IsRequired().OnDelete(DeleteBehavior.Cascade);
            });

            var allEntityTypes = modelBuilder.Model.GetEntityTypes();
            foreach (var entityType in allEntityTypes.Where(t => t.ClrType != typeof(ExtraPropertyDictionary) && !t.IsOwned()))
            {
                var entityBuilder = modelBuilder.Entity(entityType.ClrType);
                entityBuilder.TryConfigureExtraProperties();
            }

            modelBuilder.ConfigurePayments();
            modelBuilder.ConfigureFlex();
            modelBuilder.ConfigureNotifications();
            modelBuilder.ConfigureReporting();
        }
    }
}
