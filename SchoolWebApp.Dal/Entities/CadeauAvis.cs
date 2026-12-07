using Microsoft.EntityFrameworkCore;

namespace SchoolWebApp.Dal.Entities
{
    /// <summary>
    /// L'HEURE OFFERTE POUR UN AVIS — Min's, le 07/12/2026 (Telegram 5256) : au PREMIER avis qu'un parent écrit, 60 minutes
    /// sont ajoutées à son forfait par le même chemin que « Ajuster les heures », et il reçoit le courriel AVIS_CADEAU.
    ///
    /// UNE LIGNE PAR PARENT, POUR TOUJOURS (index unique sur `parent_id`) et SANS LIEN AVEC L'AVIS : modifier son avis,
    /// le retirer puis en écrire un autre, ou cliquer deux fois sur « Envoyer » ne redonne rien. La ligne survit à la
    /// suppression de l'avis, c'est elle qui s'en souvient.
    ///
    /// Statuts : `Credite` (heure ajoutée), `EnAttente` (compte sans abonnement en cours : rien n'a pu être ajouté,
    /// visible dans Admin › Avis, à créditer plus tard d'un clic), `Anterieur` (parent qui avait déjà un avis avant la
    /// mise en ligne : posé par la migration, aucun cadeau, pas de rétroactivité).
    /// </summary>
    public class CadeauAvis
    {
        public const string Credite = "Credite";
        public const string EnAttente = "EnAttente";
        public const string Anterieur = "Anterieur";

        /// <summary>Le motif de la ligne Recharge, identique à un ajustement manuel.</summary>
        public const string Motif = "Cadeau avis client";

        public const int MinutesOffertes = 60;

        public int Id { get; set; }
        public int ParentId { get; set; }
        public string Statut { get; set; } = EnAttente;
        public int Minutes { get; set; }
        public DateTime CreeLe { get; set; }
        public DateTime? CrediteLe { get; set; }
    }

    public partial class SchoolWebAppDatabaseContext
    {
        public virtual DbSet<CadeauAvis> CadeauxAvis { get; set; }

        private static void ConfigurerCadeauxAvis(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<CadeauAvis>(entity =>
            {
                entity.ToTable("CadeauAvis");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ParentId).HasColumnName("parent_id");
                entity.Property(e => e.Statut).IsRequired().HasMaxLength(20).HasColumnName("statut");
                entity.Property(e => e.Minutes).HasColumnName("minutes");
                entity.Property(e => e.CreeLe).HasColumnName("cree_le");
                entity.Property(e => e.CrediteLe).HasColumnName("credite_le");

                // LE VERROU : deux dépôts simultanés du même parent, un seul passe.
                entity.HasIndex(e => e.ParentId).IsUnique();

                // Pas de clé étrangère vers Parent : la ligne ne doit jamais empêcher ni suivre un effacement de compte.
            });
        }
    }
}
