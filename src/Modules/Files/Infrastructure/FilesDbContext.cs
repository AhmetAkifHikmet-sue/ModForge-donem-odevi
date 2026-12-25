using Microsoft.EntityFrameworkCore;
using ModForge.Modules.Files.Domain;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Constants;

namespace ModForge.Modules.Files.Infrastructure;

public sealed class FilesDbContext(DbContextOptions<FilesDbContext> options) : DbContext(options)
{
    public DbSet<UploadSession> UploadSessions => Set<UploadSession>();
    public DbSet<DownloadRecord> DownloadRecords => Set<DownloadRecord>();
    public DbSet<FileScanLog> FileScanLogs => Set<FileScanLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Files);

        modelBuilder.Entity<UploadSession>(e =>
        {
            e.ToTable("upload_sessions");
            e.HasKey(x => x.Id);
            e.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            e.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
            e.HasIndex(x => x.UserId);
        });

        modelBuilder.Entity<DownloadRecord>(e =>
        {
            e.ToTable("download_records");
            e.HasKey(x => x.Id);
            e.Property(x => x.ClientFingerprintHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.Source).HasMaxLength(20).IsRequired();
            e.HasIndex(x => new { x.ModId, x.UserId });
            e.HasIndex(x => new { x.ModFileId, x.ClientFingerprintHash });
            e.HasIndex(x => new { x.ModId, x.CreatedAtUtc });
        });

        modelBuilder.Entity<FileScanLog>(e =>
        {
            e.ToTable("file_scan_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Engine).HasMaxLength(50).IsRequired();
            e.Property(x => x.Detail).HasMaxLength(1000);
            e.HasIndex(x => x.ModFileId);
        });
    }
}
