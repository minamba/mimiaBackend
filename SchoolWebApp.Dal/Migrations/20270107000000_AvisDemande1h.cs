using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Seed;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <summary>
    /// LA DEMANDE D'AVIS APRÈS 1 H DE COURS (Min's, 08/12/2026, 5445/5447). DONNÉES SEULEMENT, aucun changement de schéma
    /// (pas de modèle cible : l'instantané ne bouge pas).
    ///
    /// 1. Le modèle AVIS_DEMANDE_1H, ÉTEINT, avec le texte VALIDÉ par Min's (`mail.html`, <see cref="ModeleAvisDemande1h"/>)
    ///    inséré à l'identique, sans dépendre du modèle manuel (id 24 en ligne). Le semis met le même texte s'il manque.
    /// 2. PAS D'ENVOI EN MASSE À LA MISE EN LIGNE : chaque parent qui a DÉJÀ 3 600 s de cours est noté « Anterieur » dans
    ///    le journal des courriels automatiques (clé `parent:{id}`) ; rien ne lui partira. Min's leur écrit à la main.
    /// </summary>
    [DbContext(typeof(SchoolWebAppDatabaseContext))]
    [Migration("20270107000000_AvisDemande1h")]
    public partial class AvisDemande1h : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "IF NOT EXISTS (SELECT 1 FROM [ModeleMail] WHERE [code] = N'AVIS_DEMANDE_1H') " +
                "INSERT INTO [ModeleMail] ([nature], [code], [nom], [description], [sujet], [titre], [texte], [frequence], " +
                "[promotion], [actif], [date_creation]) " +
                "VALUES (N'Automatique', N'AVIS_DEMANDE_1H', N'Avis : demande après 1 h de cours', " +
                "N'Envoyé tout seul, une seule fois, au parent dont les enfants ont fait ensemble 1 heure de cours. " +
                "Catégorie « Demandes d’avis » (lien de désinscription). Texte validé par Min''s (mail.html du 08/12/2026).', " +
                Litteral(ModeleAvisDemande1h.Sujet) + ", " + Litteral(ModeleAvisDemande1h.Titre) + ", " +
                Litteral(ModeleAvisDemande1h.Texte) + ", N'Aucune', 0, 0, SYSUTCDATETIME());");

            migrationBuilder.Sql(
                "INSERT INTO [EnvoiAutomatique] ([code_modele], [parent_id], [cle], [occurrence], [date_envoi], [statut]) " +
                "SELECT N'AVIS_DEMANDE_1H', t.[parent_id], CONCAT(N'parent:', t.[parent_id]), SYSUTCDATETIME(), " +
                "SYSUTCDATETIME(), N'Anterieur' " +
                "FROM (SELECT a.[parent_id] FROM [ConsommationEleve] c " +
                "JOIN [Abonnement] a ON a.[id] = c.[abonnement_id] " +
                "GROUP BY a.[parent_id] HAVING SUM(CAST(c.[secondes_consommees] AS bigint)) >= 3600) t " +
                "WHERE NOT EXISTS (SELECT 1 FROM [EnvoiAutomatique] e " +
                "WHERE e.[code_modele] = N'AVIS_DEMANDE_1H' AND e.[parent_id] = t.[parent_id]);");
        }

        /// <summary>Un texte en littéral SQL Server Unicode (apostrophes doublées), sans rien changer d'autre.</summary>
        private static string Litteral(string texte) => "N'" + texte.Replace("'", "''") + "'";

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "DELETE FROM [EnvoiAutomatique] WHERE [code_modele] = N'AVIS_DEMANDE_1H' AND [statut] = N'Anterieur';");
        }
    }
}
