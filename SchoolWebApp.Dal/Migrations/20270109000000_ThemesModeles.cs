using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <inheritdoc />
    public partial class ThemesModeles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "theme",
                table: "PopupModele",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "theme",
                table: "ModeleMail",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            // LES THÈMES DE DÉPART (Min's, 12/12/2026), posés par Id sur les modèles de la prod. Ce sont des modèles de
            // courriel et de popup : aucune donnée parent ni enfant. Un Id absent ne fait rien ; tout modèle créé
            // ensuite reste sans thème (« Autres ») jusqu'à ce que Min's en choisisse un.
            foreach (var (theme, ids) in ThemesMails)
            {
                migrationBuilder.Sql(
                    $"UPDATE [ModeleMail] SET [theme] = N'{theme.Replace("'", "''")}' WHERE [id] IN ({string.Join(", ", ids)});");
            }
            migrationBuilder.Sql("UPDATE [PopupModele] SET [theme] = N'Parrainage' WHERE [id] IN (1, 2);");
        }

        private static readonly (string Theme, int[] Ids)[] ThemesMails =
        [
            ("Avis", [5, 6, 19, 20, 23, 24, 25, 26]),
            ("Parrainage", [15, 16, 18, 27]),
            ("Essai et 1re séance", [4, 8, 10, 11, 14, 17, 21, 22, 30, 31, 32, 33, 34, 35, 36]),
            ("Paiement", [12, 13]),
            ("Promotions et événements", [7, 9, 28, 29]),
            ("Suivi des parents", [1, 2, 3]),
        ];

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "theme",
                table: "PopupModele");

            migrationBuilder.DropColumn(
                name: "theme",
                table: "ModeleMail");
        }
    }
}
