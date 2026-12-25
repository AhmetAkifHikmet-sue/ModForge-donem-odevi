using Microsoft.EntityFrameworkCore;
using ModForge.Modules.Games.Domain;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Constants;

namespace ModForge.Modules.Games.Infrastructure;

public sealed class GamesDbContext(DbContextOptions<GamesDbContext> options) : DbContext(options)
{
    public DbSet<Game> Games => Set<Game>();
    public DbSet<GameCategory> Categories => Set<GameCategory>();
    public DbSet<GameVersion> Versions => Set<GameVersion>();
    public DbSet<GameTag> Tags => Set<GameTag>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Games);

        modelBuilder.Entity<Game>(e =>
        {
            e.ToTable("games");
            e.HasKey(x => x.Id);
            e.Property(x => x.Slug).HasMaxLength(100).IsRequired();
            e.Property(x => x.Name).HasMaxLength(150).IsRequired();
            e.Property(x => x.Description).HasMaxLength(2000);
            e.Property(x => x.CoverImageUrl).HasMaxLength(500);
            e.Property(x => x.BannerImageUrl).HasMaxLength(500);
            e.HasIndex(x => x.Slug).IsUnique();
            e.HasQueryFilter(x => !x.IsDeleted);
            e.HasMany(x => x.Categories).WithOne().HasForeignKey(c => c.GameId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Versions).WithOne().HasForeignKey(v => v.GameId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Tags).WithOne().HasForeignKey(t => t.GameId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<GameCategory>(e =>
        {
            e.ToTable("game_categories");
            e.HasKey(x => x.Id);
            e.Property(x => x.Slug).HasMaxLength(100).IsRequired();
            e.Property(x => x.NameTr).HasMaxLength(120).IsRequired();
            e.Property(x => x.NameEn).HasMaxLength(120).IsRequired();
            e.HasIndex(x => new { x.GameId, x.Slug }).IsUnique();
        });

        modelBuilder.Entity<GameVersion>(e =>
        {
            e.ToTable("game_versions");
            e.HasKey(x => x.Id);
            e.Property(x => x.VersionLabel).HasMaxLength(60).IsRequired();
            e.HasIndex(x => new { x.GameId, x.VersionLabel }).IsUnique();
        });

        modelBuilder.Entity<GameTag>(e =>
        {
            e.ToTable("game_tags");
            e.HasKey(x => x.Id);
            e.Property(x => x.Slug).HasMaxLength(80).IsRequired();
            e.Property(x => x.LabelTr).HasMaxLength(80).IsRequired();
            e.Property(x => x.LabelEn).HasMaxLength(80).IsRequired();
            e.HasIndex(x => new { x.GameId, x.Slug }).IsUnique();
        });
    }
}
