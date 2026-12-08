using Microsoft.EntityFrameworkCore;

namespace SchoolWebApp.Dal.Entities
{
    /// <summary>
    /// L'ONGLET « RÉSEAUX SOCIAUX » (lot 1, 07/12/2026, plan validé par Min's) : les chiffres des pubs Meta, puis
    /// d'Instagram et de X, relevés toutes les 6 h par le collecteur du VPS des agents et envoyés à
    /// `POST /admin/reseaux/releves`. Une colonne `reseau` partout (meta_ads, instagram, facebook, x) : ajouter X =
    /// de nouvelles lignes, pas de nouvelles tables.
    ///
    /// AUCUN LIEN AVEC LES PARENTS NI LES ENFANTS : ces tables ne pointent vers rien d'autre qu'elles-mêmes.
    /// </summary>
    public class ReseauCompte
    {
        public int Id { get; set; }
        public string Reseau { get; set; } = string.Empty;
        /// <summary>Ex. act_1178477824871070 (compte pub), ou l'identifiant du compte Instagram.</summary>
        public string IdExterne { get; set; } = string.Empty;
        public string Nom { get; set; } = string.Empty;
        public bool Actif { get; set; } = true;
        public DateTime CreeLe { get; set; }
    }

    /// <summary>Une campagne, un ensemble, une pub, un post, un Reel… Jamais effacé (cas figé 10).</summary>
    public class ReseauElement
    {
        public int Id { get; set; }
        public int CompteId { get; set; }
        public ReseauCompte? Compte { get; set; }
        public string Reseau { get; set; } = string.Empty;
        /// <summary>campagne, ensemble, pub, post, reel, carrousel, story, tweet.</summary>
        public string Type { get; set; } = string.Empty;
        public string IdExterne { get; set; } = string.Empty;
        public int? ParentElementId { get; set; }
        public ReseauElement? ParentElement { get; set; }
        public string Nom { get; set; } = string.Empty;
        public string Statut { get; set; } = string.Empty;
        public string? Lien { get; set; }
        public string? VignetteUrl { get; set; }
        public DateTime? PublieLe { get; set; }
        /// <summary>Vrai : chiffres totaux depuis la publication (Instagram, X). Faux : chiffres du jour (pubs).</summary>
        public bool Cumule { get; set; }
        public DateTime CreeLe { get; set; }
        public DateTime MajLe { get; set; }
    }

    /// <summary>
    /// Un relevé par élément et par jour (heure de Paris) : un relevé repassé le même jour REMPLACE la ligne (cas
    /// figé 5). Un champ null = non mesuré, jamais 0 (cas figé 13).
    /// </summary>
    public class ReseauReleveJour
    {
        public long Id { get; set; }
        public int ElementId { get; set; }
        public ReseauElement? Element { get; set; }
        public DateOnly Jour { get; set; }
        public decimal? Depense { get; set; }
        public long? Impressions { get; set; }
        public long? Portee { get; set; }
        public long? Clics { get; set; }
        public long? ClicsLien { get; set; }
        public long? Vues { get; set; }
        public long? Vues3s { get; set; }
        public long? Jaime { get; set; }
        public long? Commentaires { get; set; }
        public long? Enregistrements { get; set; }
        public long? Partages { get; set; }
        public int? DureeMoyenneVueMs { get; set; }
        public decimal? TauxPassage { get; set; }
        public int? EssaisMeta { get; set; }
        public int? AbonnementsMeta { get; set; }
        /// <summary>JSON : une mesure propre à un réseau (cpm, thruplay, actions brutes…).</summary>
        public string? Autres { get; set; }
        public DateTime ReleveLe { get; set; }
    }

    /// <summary>L'évolution d'un compte (abonnés Instagram…) : une ligne par jour, remplacée au passage suivant.</summary>
    public class ReseauCompteJour
    {
        public long Id { get; set; }
        public int CompteId { get; set; }
        public ReseauCompte? Compte { get; set; }
        public DateOnly Jour { get; set; }
        public long? Abonnes { get; set; }
        public int? Publications { get; set; }
        public long? PorteeCompte { get; set; }
        public DateTime ReleveLe { get; set; }
    }

    /// <summary>
    /// YOUTUBE NIVEAU 2 (08/12/2026, demande de Min's 5335-5336) : les chiffres DU JOUR d'une vidéo (YouTube Analytics,
    /// jamais cumulés, 2-3 j de retard). Une ligne par (vidéo, jour), REMPLACÉE au passage suivant (le collecteur renvoie
    /// les 35 derniers jours). <c>Sources</c> = JSON libre { source : vues } (nouvelle source = nouvelle clé).
    /// </summary>
    public class ReseauAnalytiqueJour
    {
        public long Id { get; set; }
        public int ElementId { get; set; }
        public ReseauElement? Element { get; set; }
        public DateOnly Jour { get; set; }
        public long? Vues { get; set; }
        public decimal? MinutesRegardees { get; set; }
        public decimal? DureeMoyenneVueS { get; set; }
        public decimal? PourcentageMoyenVu { get; set; }
        public long? AbonnesGagnes { get; set; }
        public long? AbonnesPerdus { get; set; }
        public long? Jaime { get; set; }
        public long? Commentaires { get; set; }
        public long? Partages { get; set; }
        public string? Sources { get; set; }
        public DateTime ReleveLe { get; set; }
    }

    /// <summary>
    /// YouTube : les chiffres DU JOUR de la chaîne entière (niveau 2), une ligne par (compte, jour), remplacée.
    /// <c>VuesTotales</c> (contrôle Omar #7, 08/12) = total des vues de la chaîne depuis sa création, relevé au NIVEAU 1
    /// (<c>comptes_jour[].autres.vues_totales</c>) : seul chiffre exact de la chaîne sans niveau 2 (vieilles vidéos comprises).
    /// Une ligne qui n'a que <c>VuesTotales</c> n'est PAS une ligne niveau 2.
    /// </summary>
    public class ReseauCompteAnalytiqueJour
    {
        public long Id { get; set; }
        public int CompteId { get; set; }
        public ReseauCompte? Compte { get; set; }
        public DateOnly Jour { get; set; }
        public long? Vues { get; set; }
        public decimal? MinutesRegardees { get; set; }
        public decimal? DureeMoyenneVueS { get; set; }
        public long? AbonnesGagnes { get; set; }
        public long? AbonnesPerdus { get; set; }
        public long? VuesTotales { get; set; }
        public DateTime ReleveLe { get; set; }
    }

    /// <summary>
    /// LE CALENDRIER DES PUBLICATIONS (lot 3, 07/12/2026) : une publication prévue sur un réseau. Statuts : idee, prevu,
    /// pret, publie (avec lien et id Instagram), annule. Jamais de lien vers un parent ni un enfant.
    /// </summary>
    public class PublicationPrevue
    {
        public int Id { get; set; }
        /// <summary>Repère du calendrier d'origine (ex. IG-07) : unique quand il est renseigné, sert à l'import et au VPS.</summary>
        public string? Code { get; set; }
        public string Reseau { get; set; } = "instagram";
        /// <summary>post, reel, carrousel, story, tweet…</summary>
        public string Format { get; set; } = "post";
        public string Titre { get; set; } = string.Empty;
        /// <summary>Jour et heure prévus, heure de PARIS (ce que l'équipe a écrit dans son calendrier).</summary>
        public DateTime PrevuLe { get; set; }
        public string Statut { get; set; } = "prevu";
        /// <summary>Texte de la légende à publier (plan §2.3/§4).</summary>
        public string? Legende { get; set; }
        /// <summary>Où trouver le visuel : chemin du dossier de livraison ou lien (texte libre, jamais rendu cliquable).</summary>
        public string? LienVisuel { get; set; }
        /// <summary>Qui s'en occupe (texte : « Slimane »).</summary>
        public string? Responsable { get; set; }
        public string? Notes { get; set; }
        /// <summary>Lien de la publication une fois en ligne : OBLIGATOIRE pour le statut « publie ».</summary>
        public string? Lien { get; set; }
        public string? IdExterne { get; set; }
        public DateTime? PublieLe { get; set; }
        public DateTime CreeLe { get; set; }
        public DateTime MajLe { get; set; }
    }

    public partial class SchoolWebAppDatabaseContext
    {
        public virtual DbSet<PublicationPrevue> PublicationsPrevues { get; set; }
        public virtual DbSet<ReseauCompte> ReseauComptes { get; set; }
        public virtual DbSet<ReseauElement> ReseauElements { get; set; }
        public virtual DbSet<ReseauReleveJour> ReseauRelevesJour { get; set; }
        public virtual DbSet<ReseauCompteJour> ReseauComptesJour { get; set; }
        public virtual DbSet<ReseauAnalytiqueJour> ReseauAnalytiquesJour { get; set; }
        public virtual DbSet<ReseauCompteAnalytiqueJour> ReseauComptesAnalytiqueJour { get; set; }

        private static void ConfigurerReseaux(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<ReseauCompte>(entity =>
            {
                entity.ToTable("ReseauCompte");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Reseau).IsRequired().HasMaxLength(20).HasColumnName("reseau");
                entity.Property(e => e.IdExterne).IsRequired().HasMaxLength(100).HasColumnName("id_externe");
                entity.Property(e => e.Nom).IsRequired().HasMaxLength(200).HasColumnName("nom");
                entity.Property(e => e.Actif).HasColumnName("actif");
                entity.Property(e => e.CreeLe).HasColumnName("cree_le");
                entity.HasIndex(e => new { e.Reseau, e.IdExterne }).IsUnique();
            });

            modelBuilder.Entity<ReseauElement>(entity =>
            {
                entity.ToTable("ReseauElement");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.CompteId).HasColumnName("compte_id");
                entity.Property(e => e.Reseau).IsRequired().HasMaxLength(20).HasColumnName("reseau");
                entity.Property(e => e.Type).IsRequired().HasMaxLength(20).HasColumnName("type");
                entity.Property(e => e.IdExterne).IsRequired().HasMaxLength(100).HasColumnName("id_externe");
                entity.Property(e => e.ParentElementId).HasColumnName("parent_element_id");
                entity.Property(e => e.Nom).IsRequired().HasMaxLength(400).HasColumnName("nom");
                entity.Property(e => e.Statut).IsRequired().HasMaxLength(40).HasColumnName("statut");
                entity.Property(e => e.Lien).HasMaxLength(1000).HasColumnName("lien");
                entity.Property(e => e.VignetteUrl).HasMaxLength(2000).HasColumnName("vignette_url");
                entity.Property(e => e.PublieLe).HasColumnName("publie_le");
                entity.Property(e => e.Cumule).HasColumnName("cumule");
                entity.Property(e => e.CreeLe).HasColumnName("cree_le");
                entity.Property(e => e.MajLe).HasColumnName("maj_le");
                entity.HasIndex(e => new { e.Reseau, e.IdExterne }).IsUnique();

                entity.HasOne(e => e.Compte).WithMany().HasForeignKey(e => e.CompteId).OnDelete(DeleteBehavior.Restrict);
                entity.HasOne(e => e.ParentElement).WithMany().HasForeignKey(e => e.ParentElementId).OnDelete(DeleteBehavior.NoAction);
            });

            modelBuilder.Entity<ReseauReleveJour>(entity =>
            {
                entity.ToTable("ReseauReleveJour");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ElementId).HasColumnName("element_id");
                entity.Property(e => e.Jour).HasColumnName("jour");
                entity.Property(e => e.Depense).HasPrecision(12, 2).HasColumnName("depense");
                entity.Property(e => e.Impressions).HasColumnName("impressions");
                entity.Property(e => e.Portee).HasColumnName("portee");
                entity.Property(e => e.Clics).HasColumnName("clics");
                entity.Property(e => e.ClicsLien).HasColumnName("clics_lien");
                entity.Property(e => e.Vues).HasColumnName("vues");
                entity.Property(e => e.Vues3s).HasColumnName("vues_3s");
                entity.Property(e => e.Jaime).HasColumnName("jaime");
                entity.Property(e => e.Commentaires).HasColumnName("commentaires");
                entity.Property(e => e.Enregistrements).HasColumnName("enregistrements");
                entity.Property(e => e.Partages).HasColumnName("partages");
                entity.Property(e => e.DureeMoyenneVueMs).HasColumnName("duree_moyenne_vue_ms");
                entity.Property(e => e.TauxPassage).HasPrecision(9, 4).HasColumnName("taux_passage");
                entity.Property(e => e.EssaisMeta).HasColumnName("essais_meta");
                entity.Property(e => e.AbonnementsMeta).HasColumnName("abonnements_meta");
                entity.Property(e => e.Autres).HasColumnName("autres");
                entity.Property(e => e.ReleveLe).HasColumnName("releve_le");
                entity.HasIndex(e => new { e.ElementId, e.Jour }).IsUnique();

                entity.HasOne(e => e.Element).WithMany().HasForeignKey(e => e.ElementId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ReseauCompteJour>(entity =>
            {
                entity.ToTable("ReseauCompteJour");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.CompteId).HasColumnName("compte_id");
                entity.Property(e => e.Jour).HasColumnName("jour");
                entity.Property(e => e.Abonnes).HasColumnName("abonnes");
                entity.Property(e => e.Publications).HasColumnName("publications");
                entity.Property(e => e.PorteeCompte).HasColumnName("portee_compte");
                entity.Property(e => e.ReleveLe).HasColumnName("releve_le");
                entity.HasIndex(e => new { e.CompteId, e.Jour }).IsUnique();

                entity.HasOne(e => e.Compte).WithMany().HasForeignKey(e => e.CompteId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ReseauAnalytiqueJour>(entity =>
            {
                entity.ToTable("ReseauAnalytiqueJour");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.ElementId).HasColumnName("element_id");
                entity.Property(e => e.Jour).HasColumnName("jour");
                entity.Property(e => e.Vues).HasColumnName("vues");
                entity.Property(e => e.MinutesRegardees).HasPrecision(14, 2).HasColumnName("minutes_regardees");
                entity.Property(e => e.DureeMoyenneVueS).HasPrecision(12, 2).HasColumnName("duree_moyenne_vue_s");
                entity.Property(e => e.PourcentageMoyenVu).HasPrecision(9, 4).HasColumnName("pourcentage_moyen_vu");
                entity.Property(e => e.AbonnesGagnes).HasColumnName("abonnes_gagnes");
                entity.Property(e => e.AbonnesPerdus).HasColumnName("abonnes_perdus");
                entity.Property(e => e.Jaime).HasColumnName("jaime");
                entity.Property(e => e.Commentaires).HasColumnName("commentaires");
                entity.Property(e => e.Partages).HasColumnName("partages");
                entity.Property(e => e.Sources).HasColumnName("sources");
                entity.Property(e => e.ReleveLe).HasColumnName("releve_le");
                entity.HasIndex(e => new { e.ElementId, e.Jour }).IsUnique();

                entity.HasOne(e => e.Element).WithMany().HasForeignKey(e => e.ElementId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<ReseauCompteAnalytiqueJour>(entity =>
            {
                entity.ToTable("ReseauCompteAnalytiqueJour");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.CompteId).HasColumnName("compte_id");
                entity.Property(e => e.Jour).HasColumnName("jour");
                entity.Property(e => e.Vues).HasColumnName("vues");
                entity.Property(e => e.MinutesRegardees).HasPrecision(14, 2).HasColumnName("minutes_regardees");
                entity.Property(e => e.DureeMoyenneVueS).HasPrecision(12, 2).HasColumnName("duree_moyenne_vue_s");
                entity.Property(e => e.AbonnesGagnes).HasColumnName("abonnes_gagnes");
                entity.Property(e => e.AbonnesPerdus).HasColumnName("abonnes_perdus");
                entity.Property(e => e.VuesTotales).HasColumnName("vues_totales");
                entity.Property(e => e.ReleveLe).HasColumnName("releve_le");
                entity.HasIndex(e => new { e.CompteId, e.Jour }).IsUnique();

                entity.HasOne(e => e.Compte).WithMany().HasForeignKey(e => e.CompteId).OnDelete(DeleteBehavior.Restrict);
            });

            modelBuilder.Entity<PublicationPrevue>(entity =>
            {
                entity.ToTable("PublicationPrevue");
                entity.HasKey(e => e.Id);
                entity.Property(e => e.Id).HasColumnName("id");
                entity.Property(e => e.Code).HasMaxLength(40).HasColumnName("code");
                entity.Property(e => e.Reseau).IsRequired().HasMaxLength(20).HasColumnName("reseau");
                entity.Property(e => e.Format).IsRequired().HasMaxLength(20).HasColumnName("format");
                entity.Property(e => e.Titre).IsRequired().HasMaxLength(300).HasColumnName("titre");
                entity.Property(e => e.PrevuLe).HasColumnName("prevu_le");
                entity.Property(e => e.Statut).IsRequired().HasMaxLength(20).HasColumnName("statut");
                entity.Property(e => e.Legende).HasMaxLength(4000).HasColumnName("legende");
                entity.Property(e => e.LienVisuel).HasMaxLength(1000).HasColumnName("lien_visuel");
                entity.Property(e => e.Responsable).HasMaxLength(100).HasColumnName("responsable");
                entity.Property(e => e.Notes).HasMaxLength(4000).HasColumnName("notes");
                entity.Property(e => e.Lien).HasMaxLength(1000).HasColumnName("lien");
                entity.Property(e => e.IdExterne).HasMaxLength(100).HasColumnName("id_externe");
                entity.Property(e => e.PublieLe).HasColumnName("publie_le");
                entity.Property(e => e.CreeLe).HasColumnName("cree_le");
                entity.Property(e => e.MajLe).HasColumnName("maj_le");
                entity.HasIndex(e => e.Code).IsUnique().HasFilter("[code] IS NOT NULL");
                entity.HasIndex(e => e.PrevuLe);
            });
        }
    }
}
