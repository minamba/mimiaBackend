using Microsoft.EntityFrameworkCore;

namespace SchoolWebApp.Dal.Entities
{
    /// <summary>
    /// L'ONGLET ADMIN « POPUPS » — Min's, le 11/12/2026 (Telegram 6551) : comme les mails, des MODÈLES écrits dans l'admin,
    /// puis un ENVOI qui s'affiche en fenêtre à la prochaine connexion (ou au prochain chargement de l'appli), soit à un
    /// parent et aux enfants choisis, soit à tous les parents et tous les enfants.
    ///
    /// TROIS TABLES À PART, AUCUNE COLONNE AJOUTÉE AUX FICHES PARENT / ÉLÈVE, et aucune clé étrangère vers elles : une
    /// popup ne doit jamais empêcher ni suivre l'effacement d'un compte.
    ///
    /// L'ENVOI GARDE UNE COPIE du titre, du texte et du bouton : retoucher ou supprimer le modèle ensuite ne change pas
    /// ce qui est déjà parti (comme un courriel envoyé).
    /// </summary>
    public class PopupModele
    {
        public int Id { get; set; }
        public string Nom { get; set; } = string.Empty;
        /// <summary>Le thème (Min's, 12/12/2026) qui regroupe les modèles dans l'admin ; vide = « Autres ».</summary>
        public string? Theme { get; set; }
        public string Titre { get; set; } = string.Empty;
        public string Texte { get; set; } = string.Empty;
        public string? BoutonLibelle { get; set; }
        public string? BoutonLien { get; set; }
        public DateTime CreeLe { get; set; }
        public DateTime ModifieLe { get; set; }
    }

    public class PopupEnvoi
    {
        public const string CibleTous = "tous";
        public const string CibleParent = "parent";
        /// <summary>Tous les parents SANS les enfants (popup commerciale : jamais montrée à un élève, art. L121-7 C. conso).</summary>
        public const string CibleParents = "parents";

        public int Id { get; set; }

        /// <summary>Le modèle d'origine, pour mémoire (sans clé étrangère : le modèle peut être supprimé ensuite).</summary>
        public int? ModeleId { get; set; }

        public string Titre { get; set; } = string.Empty;
        public string Texte { get; set; } = string.Empty;
        public string? BoutonLibelle { get; set; }
        public string? BoutonLien { get; set; }

        /// <summary>`tous`, `parents` (sans les enfants) ou `parent`.</summary>
        public string Cible { get; set; } = CibleParent;

        /// <summary>Le parent choisi quand `Cible` = `parent`.</summary>
        public int? ParentId { get; set; }

        public DateTime EnvoyeLe { get; set; }
        public string? EnvoyePar { get; set; }

        /// <summary>Facultative : passé cette date (UTC), la popup ne s'affiche plus à personne.</summary>
        public DateTime? FinLe { get; set; }

        /// <summary>Bouton « Retirer » de l'admin : plus affichée à personne à partir de là.</summary>
        public DateTime? RetireLe { get; set; }

        public List<PopupDestinataire> Destinataires { get; set; } = [];
    }

    /// <summary>
    /// UNE LIGNE PAR PERSONNE QUI DOIT LA VOIR : le parent (`EleveId` vide) ou un de ses enfants (`EleveId` rempli). Chacun
    /// la voit à SA connexion, une seule fois : `VueLe` se pose à la fermeture.
    /// </summary>
    public class PopupDestinataire
    {
        public int Id { get; set; }
        public int EnvoiId { get; set; }
        public PopupEnvoi? Envoi { get; set; }
        public int ParentId { get; set; }
        public int? EleveId { get; set; }
        public DateTime? VueLe { get; set; }
    }

    public partial class SchoolWebAppDatabaseContext
    {
        public virtual DbSet<PopupModele> PopupModeles { get; set; }
        public virtual DbSet<PopupEnvoi> PopupEnvois { get; set; }
        public virtual DbSet<PopupDestinataire> PopupDestinataires { get; set; }

        private static void ConfigurerPopups(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<PopupModele>(entity =>
            {
                entity.ToTable("PopupModele");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Nom).IsRequired().HasMaxLength(120).HasColumnName("nom");
                entity.Property(e => e.Theme).HasMaxLength(60).HasColumnName("theme");
                entity.Property(e => e.Titre).IsRequired().HasMaxLength(120).HasColumnName("titre");
                entity.Property(e => e.Texte).IsRequired().HasMaxLength(4000).HasColumnName("texte");
                entity.Property(e => e.BoutonLibelle).HasMaxLength(60).HasColumnName("bouton_libelle");
                entity.Property(e => e.BoutonLien).HasMaxLength(300).HasColumnName("bouton_lien");
                entity.Property(e => e.CreeLe).HasColumnName("cree_le");
                entity.Property(e => e.ModifieLe).HasColumnName("modifie_le");
            });

            modelBuilder.Entity<PopupEnvoi>(entity =>
            {
                entity.ToTable("PopupEnvoi");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ModeleId).HasColumnName("modele_id");
                entity.Property(e => e.Titre).IsRequired().HasMaxLength(120).HasColumnName("titre");
                entity.Property(e => e.Texte).IsRequired().HasMaxLength(4000).HasColumnName("texte");
                entity.Property(e => e.BoutonLibelle).HasMaxLength(60).HasColumnName("bouton_libelle");
                entity.Property(e => e.BoutonLien).HasMaxLength(300).HasColumnName("bouton_lien");
                entity.Property(e => e.Cible).IsRequired().HasMaxLength(10).HasColumnName("cible");
                entity.Property(e => e.ParentId).HasColumnName("parent_id");
                entity.Property(e => e.EnvoyeLe).HasColumnName("envoye_le");
                entity.Property(e => e.EnvoyePar).HasMaxLength(256).HasColumnName("envoye_par");
                entity.Property(e => e.FinLe).HasColumnName("fin_le");
                entity.Property(e => e.RetireLe).HasColumnName("retire_le");
            });

            modelBuilder.Entity<PopupDestinataire>(entity =>
            {
                entity.ToTable("PopupDestinataire");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.EnvoiId).HasColumnName("envoi_id");
                entity.Property(e => e.ParentId).HasColumnName("parent_id");
                entity.Property(e => e.EleveId).HasColumnName("eleve_id");
                entity.Property(e => e.VueLe).HasColumnName("vue_le");

                entity.HasOne(e => e.Envoi)
                    .WithMany(e => e.Destinataires)
                    .HasForeignKey(e => e.EnvoiId)
                    .OnDelete(DeleteBehavior.Cascade);

                // La lecture à chaque connexion : « ce parent (ou cet enfant) a-t-il une popup pas encore vue ? »
                entity.HasIndex(e => new { e.ParentId, e.EleveId, e.VueLe });
            });
        }
    }
}
