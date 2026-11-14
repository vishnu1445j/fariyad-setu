using System.Text.RegularExpressions;
using FariyadSetu.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace FariyadSetu.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Jurisdiction> Jurisdictions => Set<Jurisdiction>();
    public DbSet<Branch> Branches => Set<Branch>();
    public DbSet<Officer> Officers => Set<Officer>();
    public DbSet<AuditEntry> AuditLogs => Set<AuditEntry>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<SubCategory> SubCategories => Set<SubCategory>();
    public DbSet<RoutingRule> RoutingRules => Set<RoutingRule>();
    public DbSet<Holiday> Holidays => Set<Holiday>();
    public DbSet<TicketSequence> TicketSequences => Set<TicketSequence>();

    public DbSet<Citizen> Citizens => Set<Citizen>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketEvent> TicketEvents => Set<TicketEvent>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<AiPrediction> AiPredictions => Set<AiPrediction>();
    public DbSet<TicketEmbedding> TicketEmbeddings => Set<TicketEmbedding>();
    public DbSet<Feedback> Feedbacks => Set<Feedback>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();

    /// <summary>The dashboard's read-only materialised view (mv_ticket_facts).</summary>
    public DbSet<TicketFact> TicketFacts => Set<TicketFact>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // ---------- masters ----------
        b.Entity<Jurisdiction>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(40).IsRequired();
            e.Property(x => x.Level).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.NameGu).HasMaxLength(200).IsRequired();
            e.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
            e.Property(x => x.LgdCode).HasMaxLength(20);
            e.HasOne(x => x.Parent)
             .WithMany(x => x.Children)
             .HasForeignKey(x => x.ParentId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.ParentId);
            e.HasIndex(x => x.Level);
        });

        b.Entity<Branch>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(40).IsRequired();
            e.Property(x => x.NameGu).HasMaxLength(200).IsRequired();
            e.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
            e.Property(x => x.Levels).HasMaxLength(100).IsRequired();
            e.Ignore(x => x.Officers);
        });

        b.Entity<Officer>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(60).IsRequired();
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.NameGu).HasMaxLength(200).IsRequired();
            e.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
            e.Property(x => x.Email).HasMaxLength(200);
            e.Property(x => x.MobileLast4).HasMaxLength(4);
            e.Property(x => x.PasswordHash).HasMaxLength(200);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Jurisdiction).WithMany().HasForeignKey(x => x.JurisdictionId).OnDelete(DeleteBehavior.Restrict);
            // The routing engine asks exactly this question: who holds this branch here?
            e.HasIndex(x => new { x.JurisdictionId, x.BranchId });
            // One account per email: officers sign in with it (sign-up stores it lower-cased).
            e.HasIndex(x => x.Email).IsUnique().HasFilter("email IS NOT NULL");
        });

        b.Entity<Category>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(40).IsRequired();
            e.Property(x => x.NameGu).HasMaxLength(200).IsRequired();
            e.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
            e.Property(x => x.Icon).HasMaxLength(60);
            e.Property(x => x.DefaultPriority).HasConversion<string>().HasMaxLength(4);
        });

        b.Entity<SubCategory>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.Property(x => x.Code).HasMaxLength(60).IsRequired();
            e.Property(x => x.NameGu).HasMaxLength(200).IsRequired();
            e.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
            e.Property(x => x.DefaultPriority).HasConversion<string>().HasMaxLength(4);
            e.HasOne(x => x.Category).WithMany(x => x.SubCategories)
             .HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<RoutingRule>(e =>
        {
            // One rule per sub-category - the whole engine depends on this being unambiguous.
            e.HasIndex(x => x.SubCategoryId).IsUnique();
            e.Property(x => x.Level).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(4);
            e.HasOne(x => x.SubCategory).WithOne(x => x.RoutingRule)
             .HasForeignKey<RoutingRule>(x => x.SubCategoryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Branch).WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Holiday>(e =>
        {
            e.HasIndex(x => x.Date).IsUnique();
            e.Property(x => x.NameGu).HasMaxLength(200).IsRequired();
            e.Property(x => x.NameEn).HasMaxLength(200).IsRequired();
            e.Property(x => x.Type).HasMaxLength(40);
        });

        b.Entity<TicketSequence>(e =>
        {
            e.HasKey(x => x.Year);
            e.Property(x => x.Year).ValueGeneratedNever();
        });

        // ---------- tickets ----------
        b.Entity<AuditEntry>(e =>
        {
            e.Property(x => x.Action).HasMaxLength(40).IsRequired();
            e.Property(x => x.ActorCode).HasMaxLength(60);
            e.Property(x => x.TargetCode).HasMaxLength(60);
            e.Property(x => x.Detail).HasMaxLength(300);
            e.HasIndex(x => x.CreatedAt);
        });

        b.Entity<Citizen>(e =>
        {
            e.HasIndex(x => x.MobileHash).IsUnique();
            e.Property(x => x.MobileLast4).HasMaxLength(4).IsRequired();
            e.Property(x => x.NameGu).HasMaxLength(200);
            e.Property(x => x.PreferredLanguage).HasMaxLength(5);
            e.HasOne(x => x.HomeVillage).WithMany().HasForeignKey(x => x.HomeVillageId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Ticket>(e =>
        {
            e.HasIndex(x => x.TicketNo).IsUnique();
            e.Property(x => x.TicketNo).HasMaxLength(20).IsRequired();
            e.Property(x => x.Channel).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(4);
            e.Property(x => x.RoutingLevel).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.SlaStage).HasConversion<string>().HasMaxLength(16);
            e.Property(x => x.SwagatRef).HasMaxLength(60);

            e.HasOne(x => x.Citizen).WithMany().HasForeignKey(x => x.CitizenId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Village).WithMany().HasForeignKey(x => x.VillageId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.SubCategory).WithMany().HasForeignKey(x => x.SubCategoryId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.AssignedOfficer).WithMany().HasForeignKey(x => x.AssignedOfficerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.AssignedBranch).WithMany().HasForeignKey(x => x.AssignedBranchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.AssignedJurisdiction).WithMany().HasForeignKey(x => x.AssignedJurisdictionId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.DuplicateOf).WithMany().HasForeignKey(x => x.DuplicateOfId).OnDelete(DeleteBehavior.Restrict);

            // The officer queue, the escalation sweep and the duplicate pre-filter.
            e.HasIndex(x => new { x.AssignedOfficerId, x.Status });
            e.HasIndex(x => new { x.Status, x.DueAt });
            e.HasIndex(x => x.NextCheckAt);
            e.HasIndex(x => new { x.VillageId, x.SubCategoryId, x.CreatedAt });
            // A resent offline complaint is found by (citizen, client ref) - see Ticket.ClientRef.
            e.Property(x => x.ClientRef).HasMaxLength(64);
            e.HasIndex(x => new { x.CitizenId, x.ClientRef }).IsUnique().HasFilter("client_ref IS NOT NULL");
        });

        b.Entity<TicketEvent>(e =>
        {
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.FromStatus).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.ToStatus).HasConversion<string>().HasMaxLength(24);
            e.Property(x => x.ActorKind).HasConversion<string>().HasMaxLength(12);
            e.HasOne(x => x.Ticket).WithMany(x => x.Events).HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ActorOfficer).WithMany().HasForeignKey(x => x.ActorOfficerId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.TicketId, x.CreatedAt });
        });

        b.Entity<Attachment>(e =>
        {
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            e.Property(x => x.ContentType).HasMaxLength(100);
            e.Property(x => x.StoragePath).HasMaxLength(500);
            e.HasOne(x => x.Ticket).WithMany(x => x.Attachments).HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AiPrediction>(e =>
        {
            e.Property(x => x.ModelVersion).HasMaxLength(100);
            e.Property(x => x.Engine).HasMaxLength(40);
            e.Property(x => x.CategoryCode).HasMaxLength(40);
            e.Property(x => x.SubCategoryCode).HasMaxLength(60);
            e.Property(x => x.SafetyOverrideCode).HasMaxLength(60);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(4);
            e.HasOne(x => x.Ticket).WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.TicketId);
        });

        b.Entity<TicketEmbedding>(e =>
        {
            e.HasKey(x => x.TicketId);
            e.Property(x => x.Model).HasMaxLength(100);
            e.HasOne(x => x.Ticket).WithOne().HasForeignKey<TicketEmbedding>(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Feedback>(e =>
        {
            e.Property(x => x.Comment).HasMaxLength(2000);
            e.HasOne(x => x.Ticket).WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Citizen).WithMany().HasForeignKey(x => x.CitizenId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.TicketId);
        });

        b.Entity<ChatMessage>(e =>
        {
            e.Property(x => x.Direction).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.TemplateKey).HasMaxLength(60);
            e.HasOne(x => x.Ticket).WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Citizen).WithMany().HasForeignKey(x => x.CitizenId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => new { x.CitizenId, x.CreatedAt });
        });

        b.Entity<Notification>(e =>
        {
            e.Property(x => x.Channel).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(12);
            e.Property(x => x.TemplateKey).HasMaxLength(60);
            e.Property(x => x.ToMasked).HasMaxLength(20);
            e.Property(x => x.Error).HasMaxLength(1000);
            e.Property(x => x.Provider).HasMaxLength(80);
            e.Property(x => x.ProviderRef).HasMaxLength(100);
            e.HasOne(x => x.Ticket).WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
        });

        b.Entity<PushSubscription>(e =>
        {
            e.Property(x => x.Endpoint).HasMaxLength(600).IsRequired();
            e.Property(x => x.P256dh).HasMaxLength(200);
            e.Property(x => x.Auth).HasMaxLength(200);
            e.HasOne(x => x.Citizen).WithMany().HasForeignKey(x => x.CitizenId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.Endpoint).IsUnique();
        });

        // The dashboard view. EF never creates or migrates it - migration DashboardFacts
        // does that in SQL - it only reads from it.
        b.Entity<TicketFact>(e =>
        {
            e.HasNoKey();
            e.ToTable((string?)null);   // a view only - never a table
            e.ToView(TicketFactsView);
            e.Property(x => x.Channel).HasConversion<string>();
            e.Property(x => x.Status).HasConversion<string>();
            e.Property(x => x.Priority).HasConversion<string>();
            e.Property(x => x.SlaStage).HasConversion<string>();
        });

        ApplySnakeCaseNames(b);
    }

    public const string TicketFactsView = "mv_ticket_facts";

    /// <summary>
    /// CLAUDE.md section 5 requires snake_case table and column names. EF Core has no built-in
    /// convention for it, so rename everything here after the model is otherwise configured.
    /// </summary>
    private static void ApplySnakeCaseNames(ModelBuilder b)
    {
        foreach (IMutableEntityType entity in b.Model.GetEntityTypes())
        {
            // Views (the dashboard facts) keep no table name at all - giving one here would
            // make EF create a real table with that name in the next migration.
            var isView = entity.GetViewName() is not null;

            // Use the CLR type name, not the DbSet name, so tables are singular and match
            // CLAUDE.md section 5 exactly: SubCategory -> sub_category, Ticket -> ticket.
            if (!isView && entity.GetTableName() is not null)
            {
                entity.SetTableName(ToSnakeCase(entity.ClrType.Name));
            }

            var storeObject = StoreObjectIdentifier.Table(
                entity.GetTableName() ?? "", entity.GetSchema());

            foreach (var property in entity.GetProperties())
            {
                var columnName = property.GetColumnName(storeObject) ?? property.Name;
                property.SetColumnName(ToSnakeCase(columnName));
            }

            foreach (var key in entity.GetKeys())
            {
                key.SetName(ToSnakeCase(key.GetName() ?? ""));
            }

            foreach (var fk in entity.GetForeignKeys())
            {
                fk.SetConstraintName(ToSnakeCase(fk.GetConstraintName() ?? ""));
            }

            foreach (var index in entity.GetIndexes())
            {
                index.SetDatabaseName(ToSnakeCase(index.GetDatabaseName() ?? ""));
            }
        }
    }

    /// <summary>TicketNo -> ticket_no, AiPrediction -> ai_prediction, IX_Ticket_TicketNo -> ix_ticket_ticket_no.</summary>
    private static string ToSnakeCase(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        var snake = Regex.Replace(name, "([a-z0-9])([A-Z])", "$1_$2");
        snake = Regex.Replace(snake, "([A-Z]+)([A-Z][a-z])", "$1_$2");
        return snake.ToLowerInvariant();
    }
}
