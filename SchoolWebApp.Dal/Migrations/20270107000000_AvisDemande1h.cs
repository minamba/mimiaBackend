using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SchoolWebApp.Dal.Entities;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <summary>
    /// LA DEMANDE D'AVIS APRÈS 1 H DE COURS (Min's, 08/12/2026, 5445/5447). DONNÉES SEULEMENT, aucun changement de schéma
    /// (pas de modèle cible : l'instantané ne bouge pas).
    ///
    /// 1. Le modèle AVIS_DEMANDE_1H, ÉTEINT, texte PROVISOIRE recopié du modèle manuel « Demande d'avis : 1 h offerte »
    ///    (id 24 en ligne) s'il existe ; sinon le semis le crée au démarrage avec un texte de secours.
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
                "SELECT TOP 1 N'Automatique', N'AVIS_DEMANDE_1H', N'Avis : demande après 1 h de cours', " +
                "N'Envoyé tout seul, une seule fois, au parent dont les enfants ont fait ensemble 1 heure de cours. " +
                "Catégorie « Demandes d’avis » (lien de désinscription). Texte PROVISOIRE (copie du modèle « Demande d’avis : " +
                "1 h offerte ») : à relire avant d’allumer.', " +
                "[sujet], [titre], [texte], N'Aucune', 0, 0, SYSUTCDATETIME() " +
                "FROM [ModeleMail] WHERE [nom] IN (N'Demande d''avis : 1 h offerte', N'Demande d’avis : 1 h offerte') " +
                "ORDER BY [id];");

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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "DELETE FROM [EnvoiAutomatique] WHERE [code_modele] = N'AVIS_DEMANDE_1H' AND [statut] = N'Anterieur';");
        }
    }
}
