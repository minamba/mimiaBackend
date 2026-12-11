using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <inheritdoc />
    public partial class Popups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PopupEnvoi",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    modele_id = table.Column<int>(type: "int", nullable: true),
                    titre = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    texte = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    bouton_libelle = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    bouton_lien = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    cible = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    parent_id = table.Column<int>(type: "int", nullable: true),
                    envoye_le = table.Column<DateTime>(type: "datetime2", nullable: false),
                    envoye_par = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    fin_le = table.Column<DateTime>(type: "datetime2", nullable: true),
                    retire_le = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PopupEnvoi", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "PopupModele",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    nom = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    titre = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    texte = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false),
                    bouton_libelle = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: true),
                    bouton_lien = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    cree_le = table.Column<DateTime>(type: "datetime2", nullable: false),
                    modifie_le = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PopupModele", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "PopupDestinataire",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    envoi_id = table.Column<int>(type: "int", nullable: false),
                    parent_id = table.Column<int>(type: "int", nullable: false),
                    eleve_id = table.Column<int>(type: "int", nullable: true),
                    vue_le = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PopupDestinataire", x => x.id);
                    table.ForeignKey(
                        name: "FK_PopupDestinataire_PopupEnvoi_envoi_id",
                        column: x => x.envoi_id,
                        principalTable: "PopupEnvoi",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PopupDestinataire_envoi_id",
                table: "PopupDestinataire",
                column: "envoi_id");

            migrationBuilder.CreateIndex(
                name: "IX_PopupDestinataire_parent_id_eleve_id_vue_le",
                table: "PopupDestinataire",
                columns: new[] { "parent_id", "eleve_id", "vue_le" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PopupDestinataire");

            migrationBuilder.DropTable(
                name: "PopupModele");

            migrationBuilder.DropTable(
                name: "PopupEnvoi");
        }
    }
}
