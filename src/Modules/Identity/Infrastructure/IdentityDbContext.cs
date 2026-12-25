using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using ModForge.Modules.Identity.Domain;
using ModForge.Platform.Persistence;
using ModForge.SharedKernel.Constants;

namespace ModForge.Modules.Identity.Infrastructure;

public sealed class IdentityDbContext(DbContextOptions<IdentityDbContext> options)
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>(options)
{
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<ExternalAccountLink> ExternalAccountLinks => Set<ExternalAccountLink>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyModuleSchema(this, ModSchemas.Identity);

        modelBuilder.Entity<ApplicationUser>(e =>
        {
            e.ToTable("users");
            e.Property(x => x.DisplayName).HasMaxLength(100).IsRequired();
            e.Property(x => x.Bio).HasMaxLength(1000);
            e.Property(x => x.AvatarUrl).HasMaxLength(500);
            e.Property(x => x.PreferredLanguage).HasMaxLength(10).IsRequired();
        });

        modelBuilder.Entity<ApplicationRole>().ToTable("roles");
        modelBuilder.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        modelBuilder.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        modelBuilder.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");
        modelBuilder.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        modelBuilder.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");

        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.ToTable("refresh_tokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.UserId);
        });

        modelBuilder.Entity<ApiKey>(e =>
        {
            e.ToTable("api_keys");
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.Prefix).HasMaxLength(16).IsRequired();
            e.Property(x => x.KeyHash).HasMaxLength(128).IsRequired();
            e.Property(x => x.ScopesCsv).HasMaxLength(500).IsRequired();
            e.HasIndex(x => x.KeyHash).IsUnique();
            e.HasIndex(x => x.UserId);
        });

        modelBuilder.Entity<ExternalAccountLink>(e =>
        {
            e.ToTable("external_accounts");
            e.HasKey(x => x.Id);
            e.Property(x => x.Provider).HasMaxLength(40).IsRequired();
            e.Property(x => x.ExternalUserId).HasMaxLength(200).IsRequired();
            e.HasIndex(x => new { x.Provider, x.ExternalUserId }).IsUnique();
            e.HasIndex(x => x.UserId);
        });
    }
}
