using Microsoft.EntityFrameworkCore;
using ModForge.Modules.Mods.Domain;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Constants;

namespace ModForge.Modules.Mods.Infrastructure;

public sealed class ModsDbContext(DbContextOptions<ModsDbContext> options) : DbContext(options)
{
    public DbSet<Mod> Mods => Set<Mod>();
    public DbSet<ModAuthor> ModAuthors => Set<ModAuthor>();
    public DbSet<ModFile> ModFiles => Set<ModFile>();
    public DbSet<ModDependency> ModDependencies => Set<ModDependency>();
    public DbSet<ModConflict> ModConflicts => Set<ModConflict>();
    public DbSet<ModMedia> ModMedia => Set<ModMedia>();
    public DbSet<ModTag> ModTags => Set<ModTag>();
    public DbSet<ModGameVersion> ModGameVersions => Set<ModGameVersion>();
    public DbSet<ModTranslation> ModTranslations => Set<ModTranslation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Mods);

        modelBuilder.Entity<Mod>(e =>
        {
            e.ToTable("mods");
            e.HasKey(x => x.Id);
            e.Property(x => x.GameSlug).HasMaxLength(100).IsRequired();
            e.Property(x => x.Slug).HasMaxLength(160).IsRequired();
            e.Property(x => x.Title).HasMaxLength(200).IsRequired();
            e.Property(x => x.Summary).HasMaxLength(500).IsRequired();
            e.Property(x => x.CurrentVersion).HasMaxLength(50).IsRequired();
            e.Property(x => x.PrimaryLanguage).HasMaxLength(10).IsRequired();
            e.HasIndex(x => new { x.GameSlug, x.Slug }).IsUnique();
            e.HasIndex(x => new { x.GameId, x.Status });
            e.HasIndex(x => x.PrimaryAuthorId);
            e.HasIndex(x => x.IsPaid);
            e.HasQueryFilter(x => !x.IsDeleted);

            e.HasMany(x => x.Authors).WithOne().HasForeignKey(a => a.ModId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Files).WithOne().HasForeignKey(f => f.ModId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Dependencies).WithOne().HasForeignKey(d => d.ModId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Conflicts).WithOne().HasForeignKey(c => c.ModId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.MediaItems).WithOne().HasForeignKey(m => m.ModId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Tags).WithOne().HasForeignKey(t => t.ModId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.CompatibleVersions).WithOne().HasForeignKey(v => v.ModId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Translations).WithOne().HasForeignKey(t => t.ModId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ModAuthor>(e =>
        {
            e.ToTable("mod_authors");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ModId, x.UserId }).IsUnique();
        });

        modelBuilder.Entity<ModFile>(e =>
        {
            e.ToTable("mod_files");
            e.HasKey(x => x.Id);
            e.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            e.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            e.Property(x => x.Version).HasMaxLength(50).IsRequired();
            e.Property(x => x.StorageKey).HasMaxLength(500);
            e.Property(x => x.Sha256Hex).HasMaxLength(64);
            e.HasIndex(x => new { x.ModId, x.Category });
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<ModDependency>().ToTable("mod_dependencies").HasKey(x => x.Id);
        modelBuilder.Entity<ModConflict>().ToTable("mod_conflicts").HasKey(x => x.Id);
        modelBuilder.Entity<ModMedia>().ToTable("mod_media").HasKey(x => x.Id);

        modelBuilder.Entity<ModTag>(e =>
        {
            e.ToTable("mod_tags");
            e.HasKey(x => x.Id);
            e.Property(x => x.Slug).HasMaxLength(80).IsRequired();
            e.HasIndex(x => new { x.ModId, x.Slug }).IsUnique();
        });

        modelBuilder.Entity<ModGameVersion>(e =>
        {
            e.ToTable("mod_game_versions");
            e.HasKey(x => x.Id);
            e.Property(x => x.VersionLabel).HasMaxLength(60).IsRequired();
            e.HasIndex(x => new { x.ModId, x.VersionLabel }).IsUnique();
        });

        modelBuilder.Entity<ModTranslation>(e =>
        {
            e.ToTable("mod_translations");
            e.HasKey(x => x.Id);
            e.Property(x => x.Language).HasMaxLength(10).IsRequired();
            e.HasIndex(x => new { x.ModId, x.Language }).IsUnique();
        });
    }
}
