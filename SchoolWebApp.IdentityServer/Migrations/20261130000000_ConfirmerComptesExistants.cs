using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.IdentityServer.Migrations
{
    /// <summary>
    /// TOUS LES COMPTES DÉJÀ INSCRITS PASSENT À « ADRESSE CONFIRMÉE » — Camara, le 30/11/2026 : « un script qui se
    /// lancera une fois pour mettre tous ceux qui sont déjà inscrits à oui ». Une migration plutôt qu'un worker : elle
    /// s'exécute UNE fois, au déploiement, et seuls les comptes existant à ce moment-là sont confirmés. Les inscriptions
    /// suivantes par le formulaire devront cliquer sur le lien ; celles de l'administration et de Google sont
    /// confirmées d'office par leur code (ComptesAdminController, AccountController).
    ///
    /// Aucun changement de modèle : le Designer est la copie du snapshot.
    /// </summary>
    public partial class ConfirmerComptesExistants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE [AspNetUsers] SET [EmailConfirmed] = 1 WHERE [EmailConfirmed] = 0;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Rien à défaire : on ne sait plus quels comptes n'étaient pas confirmés.
        }
    }
}
