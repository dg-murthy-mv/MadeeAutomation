using MadeeAutomation.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MadeeAutomation.Infrastructure.Persistence;

/// <summary>
/// Schema is managed by the SQL scripts in /database (not EF migrations) - same approach as Merkai.
/// If you add a property here, add the column in a new numbered script too.
/// </summary>
public class AutomationDbContext : DbContext
{
    public AutomationDbContext(DbContextOptions<AutomationDbContext> options) : base(options) { }

    public DbSet<ClientConfig> ClientConfigs => Set<ClientConfig>();
    public DbSet<WorkflowDefinition> WorkflowDefinitions => Set<WorkflowDefinition>();
    public DbSet<ExecutionLog> ExecutionLogs => Set<ExecutionLog>();
    public DbSet<InboundEvent> InboundEvents => Set<InboundEvent>();
    public DbSet<AdminUser> AdminUsers => Set<AdminUser>();
    public DbSet<PasswordResetToken> PasswordResetTokens => Set<PasswordResetToken>();
    public DbSet<MenuItem> MenuItems => Set<MenuItem>();
    public DbSet<OpeningHours> OpeningHours => Set<OpeningHours>();
    public DbSet<ClosedDate> ClosedDates => Set<ClosedDate>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<ServiceItem> ServiceItems => Set<ServiceItem>();
    public DbSet<StaffMember> StaffMembers => Set<StaffMember>();
    public DbSet<StaffService> StaffServices => Set<StaffService>();
    public DbSet<Booking> Bookings => Set<Booking>();
    public DbSet<StaffSession> StaffSessions => Set<StaffSession>();
    public DbSet<BookingMessage> BookingMessages => Set<BookingMessage>();
    public DbSet<WaitlistEntry> WaitlistEntries => Set<WaitlistEntry>();
    public DbSet<AiUsageRecord> AiUsage => Set<AiUsageRecord>();
    public DbSet<SubscriptionPayment> SubscriptionPayments => Set<SubscriptionPayment>();
    public DbSet<SubscriptionNotice> SubscriptionNotices => Set<SubscriptionNotice>();
    public DbSet<ReviewClick> ReviewClicks => Set<ReviewClick>();
    public DbSet<DataDeletionRecord> DataDeletionRecords => Set<DataDeletionRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ClientConfig>(entity =>
        {
            entity.Property(c => c.TaxName).HasMaxLength(20);
            entity.Property(c => c.TaxRatePercent).HasPrecision(5, 2);
            entity.Property(c => c.HomeServiceFee).HasPrecision(18, 2);
            entity.Property(c => c.MonthlyReportSentFor).HasMaxLength(7);
            entity.Property(c => c.WhatsAppTemplateLanguage).HasMaxLength(20);
            entity.Property(c => c.WhatsAppTemplateReminder).HasMaxLength(100);
            entity.Property(c => c.WhatsAppTemplateFollowUp).HasMaxLength(100);
            entity.Property(c => c.WhatsAppTemplateFeedback).HasMaxLength(100);
            entity.Property(c => c.WhatsAppTemplateWaitlist).HasMaxLength(100);
            entity.ToTable("ClientConfigs");
            entity.HasIndex(c => c.ClientCode).IsUnique();
            entity.Property(c => c.ClientName).HasMaxLength(200).IsRequired();
            entity.Property(c => c.ClientCode).HasMaxLength(50).IsRequired();
            entity.Ignore(c => c.CanRunWorkflows);
            entity.Ignore(c => c.EffectiveFallbackReply);
            entity.Ignore(c => c.UsesSecondReminder);
            entity.Ignore(c => c.UsesFeedback);
            entity.Ignore(c => c.UsesWaitlist);
            entity.Ignore(c => c.UsesReviewRequests);
            entity.Property(c => c.GoogleReviewUrl).HasMaxLength(500);
            entity.Property(c => c.FacebookReviewUrl).HasMaxLength(500);
            entity.Property(c => c.PlanPrice).HasPrecision(18, 2);
            entity.Property(c => c.PlanNote).HasMaxLength(500);
            entity.Property(c => c.FallbackReplyText).HasMaxLength(1000);
            entity.Property(c => c.StaffAlertEmail).HasMaxLength(256);
            entity.Property(c => c.StaffAlertLineUserId).HasMaxLength(100);
        });

        modelBuilder.Entity<AdminUser>(entity =>
        {
            entity.ToTable("AdminUsers");
            entity.HasIndex(u => u.Email).IsUnique();
            entity.Property(u => u.Email).HasMaxLength(256).IsRequired();
            entity.Property(u => u.DisplayName).HasMaxLength(200).IsRequired();
            entity.Property(u => u.PasswordHash).HasMaxLength(500).IsRequired();
            entity.Property(u => u.SecurityStamp).HasMaxLength(64).IsRequired();
            entity.Property(u => u.TimeZoneId).HasMaxLength(64).IsRequired();
            entity.HasIndex(u => u.ClientConfigId);
            entity.Ignore(u => u.IsClientUser);
        });

        modelBuilder.Entity<Conversation>(entity =>
        {
            entity.ToTable("Conversations");
            entity.HasIndex(c => new { c.ClientConfigId, c.Channel, c.CustomerId }).IsUnique();
            entity.Property(c => c.Channel).HasMaxLength(20).IsRequired();
            entity.Property(c => c.CustomerId).HasMaxLength(200).IsRequired();
            entity.Property(c => c.State).HasMaxLength(30).IsRequired();
            entity.Property(c => c.Language).HasMaxLength(40);
            entity.Property(c => c.LastCategory).HasMaxLength(100);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.ToTable("Orders");
            entity.HasIndex(o => new { o.ClientConfigId, o.OrderNumber }).IsUnique();
            entity.HasIndex(o => new { o.ClientConfigId, o.OrderDate });
            entity.HasIndex(o => new { o.ClientConfigId, o.CreatedAtUtc });
            entity.Property(o => o.Reference).HasMaxLength(100).IsRequired();
            entity.Property(o => o.PosOrderId).HasMaxLength(100);
            entity.Property(o => o.PosError).HasMaxLength(300);
            entity.Property(o => o.Channel).HasMaxLength(20).IsRequired();
            entity.Property(o => o.CustomerId).HasMaxLength(200);
            entity.Property(o => o.CustomerName).HasMaxLength(200);
            entity.Property(o => o.Currency).HasMaxLength(3);
            entity.Property(o => o.Total).HasPrecision(18, 2);
            entity.Property(o => o.Subtotal).HasPrecision(18, 2);
            entity.Property(o => o.TaxAmount).HasPrecision(18, 2);
            entity.Property(o => o.TaxName).HasMaxLength(20);
            entity.Property(o => o.TaxRatePercent).HasPrecision(5, 2);
            entity.Property(o => o.RequestedForText).HasMaxLength(200);
            entity.Property(o => o.CustomerNote).HasMaxLength(1000);
            entity.Property(o => o.StatusChangedBy).HasMaxLength(200);
            entity.Property(o => o.Language).HasMaxLength(40);
            entity.Property(o => o.CancelReason).HasMaxLength(300);
            entity.Property(o => o.CustomerNoticeNote).HasMaxLength(500);
            entity.HasMany(o => o.Items).WithOne().HasForeignKey(i => i.OrderId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderItem>(entity =>
        {
            entity.ToTable("OrderItems");
            entity.HasIndex(i => i.MenuItemId);
            entity.Property(i => i.Name).HasMaxLength(200).IsRequired();
            entity.Property(i => i.UnitPrice).HasPrecision(18, 2);
            entity.Property(i => i.LineTotal).HasPrecision(18, 2);
        });

        modelBuilder.Entity<MenuItem>(entity =>
        {
            entity.ToTable("MenuItems");
            entity.HasIndex(m => m.ClientConfigId);
            entity.Property(m => m.Name).HasMaxLength(200).IsRequired();
            entity.Property(m => m.Category).HasMaxLength(100);
            entity.Property(m => m.Aliases).HasMaxLength(500);
            entity.Property(m => m.Price).HasPrecision(18, 2);
            entity.Ignore(m => m.AliasList);
        });

        // ---- Appointments ----
        modelBuilder.Entity<ServiceItem>(entity =>
        {
            entity.ToTable("ServiceItems");
            entity.HasIndex(s => s.ClientConfigId);
            entity.Property(s => s.Name).HasMaxLength(200).IsRequired();
            entity.Property(s => s.Category).HasMaxLength(100);
            entity.Property(s => s.Description).HasMaxLength(500);
            entity.Property(s => s.Price).HasPrecision(18, 2);
        });

        modelBuilder.Entity<StaffMember>(entity =>
        {
            entity.ToTable("StaffMembers");
            entity.HasIndex(s => s.ClientConfigId);
            entity.Property(s => s.Name).HasMaxLength(100).IsRequired();
            entity.Property(s => s.Title).HasMaxLength(100);
            entity.Property(s => s.Gender).HasMaxLength(1);
            entity.Property(s => s.ConsultationFee).HasPrecision(18, 2);
            entity.Property(s => s.Languages).HasMaxLength(200);
            entity.Property(s => s.Bio).HasMaxLength(1000);
            entity.HasMany(s => s.Services).WithOne().HasForeignKey(x => x.StaffMemberId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(s => s.Sessions).WithOne().HasForeignKey(x => x.StaffMemberId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StaffSession>(entity =>
        {
            entity.ToTable("StaffSessions");
            entity.HasIndex(x => x.StaffMemberId);
        });

        modelBuilder.Entity<BookingMessage>(entity =>
        {
            entity.ToTable("BookingMessages");
            entity.HasIndex(m => new { m.SentAtUtc, m.DueUtc });
            entity.HasIndex(m => new { m.BookingId, m.Kind });
            entity.Property(m => m.Kind).HasMaxLength(20).IsRequired();
            entity.Property(m => m.Note).HasMaxLength(300);
        });

        modelBuilder.Entity<WaitlistEntry>(entity =>
        {
            entity.ToTable("WaitlistEntries");
            entity.HasIndex(w => new { w.ClientConfigId, w.Status });
            entity.HasIndex(w => w.Status);
            entity.Property(w => w.ServiceName).HasMaxLength(200).IsRequired();
            entity.Property(w => w.Preference).HasMaxLength(10).IsRequired();
            entity.Property(w => w.StaffName).HasMaxLength(100);
            entity.Property(w => w.Channel).HasMaxLength(20).IsRequired();
            entity.Property(w => w.CustomerId).HasMaxLength(200).IsRequired();
            entity.Property(w => w.CustomerName).HasMaxLength(200);
            entity.Property(w => w.Language).HasMaxLength(40);
            entity.Property(w => w.Note).HasMaxLength(300);
        });

        modelBuilder.Entity<StaffService>(entity =>
        {
            entity.ToTable("StaffServices");
            entity.HasKey(x => new { x.StaffMemberId, x.ServiceItemId });
            entity.HasIndex(x => x.ServiceItemId);
            entity.HasOne<ServiceItem>().WithMany().HasForeignKey(x => x.ServiceItemId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Booking>(entity =>
        {
            entity.ToTable("Bookings");
            entity.HasIndex(b => new { b.ClientConfigId, b.BookingNumber }).IsUnique();
            entity.HasIndex(b => new { b.ClientConfigId, b.LocalDate });
            entity.HasIndex(b => new { b.StaffMemberId, b.BusyFromUtc });
            entity.HasIndex(b => new { b.Status, b.ReminderDueUtc });
            entity.HasIndex(b => new { b.ClientConfigId, b.Channel, b.CustomerId });
            entity.Property(b => b.Reference).HasMaxLength(30).IsRequired();
            entity.Property(b => b.Source).HasMaxLength(10).IsRequired();
            entity.Property(b => b.Channel).HasMaxLength(20).IsRequired();
            entity.Property(b => b.CustomerId).HasMaxLength(200);
            entity.Property(b => b.CustomerName).HasMaxLength(200);
            entity.Property(b => b.CustomerPhone).HasMaxLength(30);
            entity.Property(b => b.ServiceName).HasMaxLength(200).IsRequired();
            entity.Property(b => b.Currency).HasMaxLength(3);
            entity.Property(b => b.Price).HasPrecision(18, 2);
            entity.Property(b => b.VisitType).HasMaxLength(10);
            entity.Property(b => b.FollowUpNote).HasMaxLength(1000);
            entity.Property(b => b.FeedbackComment).HasMaxLength(1000);
            entity.Property(b => b.HomeServiceFee).HasPrecision(18, 2);
            entity.Property(b => b.Total).HasPrecision(18, 2);
            entity.Property(b => b.StaffName).HasMaxLength(100);
            entity.Property(b => b.StaffPreference).HasMaxLength(10).IsRequired();
            entity.Property(b => b.HomeAddress).HasMaxLength(500);
            entity.Property(b => b.CustomerNote).HasMaxLength(1000);
            entity.Property(b => b.StatusChangedBy).HasMaxLength(200);
            entity.Property(b => b.StatusReason).HasMaxLength(300);
            entity.Property(b => b.Language).HasMaxLength(40);
            entity.Property(b => b.CustomerNoticeNote).HasMaxLength(500);
            entity.Property(b => b.ReminderNote).HasMaxLength(300);
        });

        // ---- Plans ----
        modelBuilder.Entity<SubscriptionPayment>(entity =>
        {
            entity.ToTable("SubscriptionPayments");
            entity.HasIndex(p => new { p.ClientConfigId, p.PaidOn });
            entity.HasIndex(p => p.PaidOn);
            entity.Property(p => p.Amount).HasPrecision(18, 2);
            entity.Property(p => p.Currency).HasMaxLength(3).IsRequired();
            entity.Property(p => p.Method).HasMaxLength(50).IsRequired();
            entity.Property(p => p.Reference).HasMaxLength(100);
            entity.Property(p => p.Note).HasMaxLength(500);
            entity.Property(p => p.RecordedBy).HasMaxLength(256).IsRequired();
        });

        // ---- Review booster ----
        modelBuilder.Entity<ReviewClick>(entity =>
        {
            entity.ToTable("ReviewClicks");
            entity.HasIndex(c => new { c.ClientConfigId, c.ClickedAtUtc });
            entity.Property(c => c.Site).HasMaxLength(20).IsRequired();
        });

        // ---- Privacy: proof of deletions (no customer details in it) ----
        modelBuilder.Entity<DataDeletionRecord>(entity =>
        {
            entity.ToTable("DataDeletionRecords");
            entity.HasIndex(r => new { r.ClientConfigId, r.DeletedAtUtc });
            entity.Property(r => r.Kind).HasMaxLength(20).IsRequired();
            entity.Property(r => r.Subject).HasMaxLength(200).IsRequired();
            entity.Property(r => r.Summary).HasMaxLength(500).IsRequired();
            entity.Property(r => r.Note).HasMaxLength(300);
            entity.Property(r => r.DeletedBy).HasMaxLength(256).IsRequired();
        });

        modelBuilder.Entity<SubscriptionNotice>(entity =>
        {
            entity.ToTable("SubscriptionNotices");
            entity.HasIndex(n => new { n.ClientConfigId, n.NoticeKey }).IsUnique();
            entity.Property(n => n.NoticeKey).HasMaxLength(200).IsRequired();
        });

        // ---- Reports ----
        modelBuilder.Entity<AiUsageRecord>(entity =>
        {
            entity.ToTable("AiUsage");
            entity.HasIndex(a => new { a.ClientConfigId, a.CreatedAtUtc });
            entity.HasIndex(a => a.CreatedAtUtc);
            entity.Property(a => a.Purpose).HasMaxLength(50).IsRequired();
            entity.Property(a => a.Model).HasMaxLength(100).IsRequired();
            entity.Property(a => a.CostUsd).HasPrecision(18, 6);
        });

        modelBuilder.Entity<OpeningHours>(entity =>
        {
            entity.ToTable("OpeningHours");
            entity.HasIndex(h => h.ClientConfigId);
        });

        modelBuilder.Entity<ClosedDate>(entity =>
        {
            entity.ToTable("ClosedDates");
            entity.HasIndex(c => new { c.ClientConfigId, c.Date }).IsUnique();
            entity.Property(c => c.Reason).HasMaxLength(200);
        });

        modelBuilder.Entity<PasswordResetToken>(entity =>
        {
            entity.ToTable("PasswordResetTokens");
            entity.HasIndex(t => t.TokenHash).IsUnique();
            entity.Property(t => t.TokenHash).HasMaxLength(64).IsRequired();
        });

        modelBuilder.Entity<WorkflowDefinition>(entity =>
        {
            entity.Property(w => w.LastRunStatus).HasMaxLength(300);
            entity.HasIndex(w => new { w.TriggerType, w.IsEnabled, w.NextRunAtUtc });
            entity.ToTable("WorkflowDefinitions");
            entity.HasOne(w => w.ClientConfig)
                  .WithMany(c => c.Workflows)
                  .HasForeignKey(w => w.ClientConfigId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.Property(w => w.HandlerKey).HasMaxLength(100).IsRequired();
            entity.Property(w => w.Name).HasMaxLength(200).IsRequired();
            entity.Property(w => w.Channel).HasMaxLength(20);
        });

        modelBuilder.Entity<ExecutionLog>(entity =>
        {
            entity.ToTable("ExecutionLogs");
            entity.HasOne(e => e.WorkflowDefinition)
                  .WithMany(w => w.ExecutionLogs)
                  .HasForeignKey(e => e.WorkflowDefinitionId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.Property(e => e.Channel).HasMaxLength(20);
            entity.Property(e => e.CustomerId).HasMaxLength(100);

            // Index for the Admin dashboard's "recent executions per client" query.
            entity.HasIndex(e => new { e.ClientConfigId, e.StartedAtUtc });
        });

        modelBuilder.Entity<InboundEvent>(entity =>
        {
            entity.ToTable("InboundEvents");
            entity.Property(e => e.Channel).HasMaxLength(20).IsRequired();
            entity.Property(e => e.ExternalEventId).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Kind).HasMaxLength(20).IsRequired();
            entity.Property(e => e.CustomerId).HasMaxLength(100);
            entity.Property(e => e.CustomerName).HasMaxLength(200);
            entity.Property(e => e.ReplyToken).HasMaxLength(200);
            entity.Property(e => e.LastError).HasMaxLength(2000);

            // The duplicate guard: a re-delivered event hits this index and is ignored.
            entity.HasIndex(e => new { e.ClientConfigId, e.Channel, e.ExternalEventId }).IsUnique();
            entity.HasIndex(e => new { e.Status, e.ReceivedAtUtc });
            entity.HasIndex(e => new { e.ClientConfigId, e.ReceivedAtUtc });   // reports
        });

        // Every DateTime in this model is UTC. SQL Server hands datetime2 back with Kind=Unspecified,
        // so mark it Utc on the way out - views can then convert to the client's time zone safely.
        var utcConverter = new ValueConverter<DateTime, DateTime>(
            v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        var nullableUtcConverter = new ValueConverter<DateTime?, DateTime?>(
            v => v.HasValue ? (v.Value.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v.Value, DateTimeKind.Utc)) : v,
            v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                if (property.ClrType == typeof(DateTime)) property.SetValueConverter(utcConverter);
                else if (property.ClrType == typeof(DateTime?)) property.SetValueConverter(nullableUtcConverter);
            }
        }
    }
}
