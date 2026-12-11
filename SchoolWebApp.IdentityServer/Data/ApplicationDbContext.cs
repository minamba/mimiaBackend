using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace SchoolWebApp.IdentityServer.Data
{
    /// <summary>
    /// Contexte de la base d'identité (SCHOOL_Identity_Database).
    /// Contient les tables ASP.NET Identity + les tables OpenIddict
    /// (applications, autorisations, scopes, jetons).
    /// Distinct de SchoolWebAppDatabaseContext, qui porte le métier.
    /// </summary>
    public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<ApplicationUser>(entity =>
            {
                entity.Property(e => e.Prenom).HasMaxLength(100);
                entity.Property(e => e.Nom).HasMaxLength(100);
                entity.Property(e => e.FournisseurExterne).HasMaxLength(50);
            });

            // Relances de confirmation : une petite table à part, sans clé étrangère vers AspNetUsers
            // (voir RelanceConfirmationSuivi).
            builder.Entity<RelanceConfirmationSuivi>(entity =>
            {
                entity.ToTable("RelancesConfirmation");
                entity.HasKey(e => e.UserId);
                entity.Property(e => e.UserId).HasMaxLength(450);
            });
        }

        public DbSet<RelanceConfirmationSuivi> RelancesConfirmation => Set<RelanceConfirmationSuivi>();
    }
}
