using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <inheritdoc />
    public partial class ReseauxSociaux : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReseauCompte",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    reseau = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    id_externe = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    nom = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    actif = table.Column<bool>(type: "bit", nullable: false),
                    cree_le = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReseauCompte", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ReseauCompteJour",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    compte_id = table.Column<int>(type: "int", nullable: false),
                    jour = table.Column<DateOnly>(type: "date", nullable: false),
                    abonnes = table.Column<long>(type: "bigint", nullable: true),
                    publications = table.Column<int>(type: "int", nullable: true),
                    portee_compte = table.Column<long>(type: "bigint", nullable: true),
                    releve_le = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReseauCompteJour", x => x.id);
                    table.ForeignKey(
                        name: "FK_ReseauCompteJour_ReseauCompte_compte_id",
                        column: x => x.compte_id,
                        principalTable: "ReseauCompte",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReseauElement",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    compte_id = table.Column<int>(type: "int", nullable: false),
                    reseau = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    id_externe = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    parent_element_id = table.Column<int>(type: "int", nullable: true),
                    nom = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    statut = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    lien = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    vignette_url = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    publie_le = table.Column<DateTime>(type: "datetime2", nullable: true),
                    cumule = table.Column<bool>(type: "bit", nullable: false),
                    cree_le = table.Column<DateTime>(type: "datetime2", nullable: false),
                    maj_le = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReseauElement", x => x.id);
                    table.ForeignKey(
                        name: "FK_ReseauElement_ReseauCompte_compte_id",
                        column: x => x.compte_id,
                        principalTable: "ReseauCompte",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ReseauElement_ReseauElement_parent_element_id",
                        column: x => x.parent_element_id,
                        principalTable: "ReseauElement",
                        principalColumn: "id");
                });

            migrationBuilder.CreateTable(
                name: "ReseauReleveJour",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    element_id = table.Column<int>(type: "int", nullable: false),
                    jour = table.Column<DateOnly>(type: "date", nullable: false),
                    depense = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    impressions = table.Column<long>(type: "bigint", nullable: true),
                    portee = table.Column<long>(type: "bigint", nullable: true),
                    clics = table.Column<long>(type: "bigint", nullable: true),
                    clics_lien = table.Column<long>(type: "bigint", nullable: true),
                    vues = table.Column<long>(type: "bigint", nullable: true),
                    vues_3s = table.Column<long>(type: "bigint", nullable: true),
                    jaime = table.Column<long>(type: "bigint", nullable: true),
                    commentaires = table.Column<long>(type: "bigint", nullable: true),
                    enregistrements = table.Column<long>(type: "bigint", nullable: true),
                    partages = table.Column<long>(type: "bigint", nullable: true),
                    duree_moyenne_vue_ms = table.Column<int>(type: "int", nullable: true),
                    taux_passage = table.Column<decimal>(type: "decimal(9,4)", precision: 9, scale: 4, nullable: true),
                    essais_meta = table.Column<int>(type: "int", nullable: true),
                    abonnements_meta = table.Column<int>(type: "int", nullable: true),
                    autres = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    releve_le = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReseauReleveJour", x => x.id);
                    table.ForeignKey(
                        name: "FK_ReseauReleveJour_ReseauElement_element_id",
                        column: x => x.element_id,
                        principalTable: "ReseauElement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReseauCompte_reseau_id_externe",
                table: "ReseauCompte",
                columns: new[] { "reseau", "id_externe" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReseauCompteJour_compte_id_jour",
                table: "ReseauCompteJour",
                columns: new[] { "compte_id", "jour" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReseauElement_compte_id",
                table: "ReseauElement",
                column: "compte_id");

            migrationBuilder.CreateIndex(
                name: "IX_ReseauElement_parent_element_id",
                table: "ReseauElement",
                column: "parent_element_id");

            migrationBuilder.CreateIndex(
                name: "IX_ReseauElement_reseau_id_externe",
                table: "ReseauElement",
                columns: new[] { "reseau", "id_externe" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReseauReleveJour_element_id_jour",
                table: "ReseauReleveJour",
                columns: new[] { "element_id", "jour" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReseauCompteJour");

            migrationBuilder.DropTable(
                name: "ReseauReleveJour");

            migrationBuilder.DropTable(
                name: "ReseauElement");

            migrationBuilder.DropTable(
                name: "ReseauCompte");
        }
    }
}
