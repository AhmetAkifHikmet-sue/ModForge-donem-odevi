using Microsoft.EntityFrameworkCore;
using ModForge.Platform.Audit;
using ModForge.Platform.Outbox;
using ModForge.SharedKernel.Constants;

namespace ModForge.Platform.Persistence;

public sealed class PlatformDbContext(DbContextOptions<PlatformDbContext> options) : DbContext(options)
{
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<EmailOutboxRecord> EmailOutbox => Set<EmailOutboxRecord>();
    public DbSet<ActivityAuditLog> ActivityAuditLogs => Set<ActivityAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Platform);

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("outbox_messages");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.EventType).HasMaxLength(200).IsRequired();
            entity.Property(x => x.PayloadJson).IsRequired();
            entity.Property(x => x.LastError).HasMaxLength(2000);
            entity.HasIndex(x => new { x.ProcessedAtUtc, x.OccurredAtUtc });
        });

        modelBuilder.Entity<EmailOutboxRecord>(entity =>
        {
            entity.ToTable("email_outbox");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ToAddress).HasMaxLength(320).IsRequired();
            entity.Property(x => x.Subject).HasMaxLength(500).IsRequired();
            entity.Property(x => x.Language).HasMaxLength(10).IsRequired();
            entity.Property(x => x.Error).HasMaxLength(2000);
            entity.HasIndex(x => x.CreatedAtUtc);
        });

        modelBuilder.Entity<ActivityAuditLog>(entity =>
        {
            entity.ToTable("activity_audit_logs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Action).HasMaxLength(120).IsRequired();
            entity.Property(x => x.ActorUserName).HasMaxLength(120);
            entity.Property(x => x.ActorEmail).HasMaxLength(240);
            entity.Property(x => x.ActorRole).HasMaxLength(64);
            entity.Property(x => x.TargetType).HasMaxLength(80).IsRequired();
            entity.Property(x => x.TargetId).HasMaxLength(160).IsRequired();
            entity.Property(x => x.TargetTitle).HasMaxLength(240);
            entity.Property(x => x.Summary).HasMaxLength(1000).IsRequired();
            entity.Property(x => x.Currency).HasMaxLength(12);
            entity.Property(x => x.ClientIp).HasMaxLength(64);
            entity.Property(x => x.UserAgent).HasMaxLength(300);
            entity.HasIndex(x => x.OccurredAtUtc);
            entity.HasIndex(x => new { x.Category, x.OccurredAtUtc });
            entity.HasIndex(x => new { x.ActorUserId, x.OccurredAtUtc });
        });
    }
}
