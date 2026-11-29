using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <summary>
    /// LES ANNALES DU BREVET ET DU BAC — Camara, le 29/11/2026 : les sujets officiels de l'année précédente, récupérés
    /// une fois par an, et leur fiche de structure, validée dans l'admin avant de servir aux exercices type. Les PDF
    /// sont sur le disque (sous-dossier <c>annales/</c> du disque des cours de contrôle), jamais en base.
    /// </summary>
    /// <remarks>ÉCRITE À LA MAIN, Designer copié du snapshot complété, comme les précédentes.</remarks>
    public partial class Annales : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AnnaleCampagne",
                columns: table => new
                {
                    annee = table.Column<int>(type: "int", nullable: false),
                    page_url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    lien_manuel = table.Column<bool>(type: "bit", nullable: false),
                    page_trouvee_le = table.Column<DateTime>(type: "datetime2", nullable: true),
                    traitee_le = table.Column<DateTime>(type: "datetime2", nullable: true),
                    derniere_tentative_le = table.Column<DateTime>(type: "datetime2", nullable: true),
                    alerte_trouvee_le = table.Column<DateTime>(type: "datetime2", nullable: true),
                    alerte_introuvable_le = table.Column<DateTime>(type: "datetime2", nullable: true),
                    erreur = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    sujets = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnnaleCampagne", x => x.annee);
                });

            migrationBuilder.CreateTable(
                name: "AnnaleSujet",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    annee = table.Column<int>(type: "int", nullable: false),
                    epreuve_code = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    cle = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    statut = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: false),
                    fiche = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    erreur = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    source = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    date_creation = table.Column<DateTime>(type: "datetime2", nullable: false),
                    fiche_le = table.Column<DateTime>(type: "datetime2", nullable: true),
                    valide_le = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnnaleSujet", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "AnnaleDocument",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    sujet_id = table.Column<int>(type: "int", nullable: false),
                    nom = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    url = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    chemin = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    taille = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnnaleDocument", x => x.id);
                    table.ForeignKey(
                        name: "FK_AnnaleDocument_AnnaleSujet_sujet_id",
                        column: x => x.sujet_id,
                        principalTable: "AnnaleSujet",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AnnaleDocument_sujet_id",
                table: "AnnaleDocument",
                column: "sujet_id");

            migrationBuilder.CreateIndex(
                name: "IX_AnnaleSujet_cle_annee",
                table: "AnnaleSujet",
                columns: new[] { "cle", "annee" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "AnnaleDocument");
            migrationBuilder.DropTable(name: "AnnaleSujet");
            migrationBuilder.DropTable(name: "AnnaleCampagne");
        }
    }
}
