using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <inheritdoc />
    public partial class YoutubeAnalytique : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ReseauAnalytiqueJour",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    element_id = table.Column<int>(type: "int", nullable: false),
                    jour = table.Column<DateOnly>(type: "date", nullable: false),
                    vues = table.Column<long>(type: "bigint", nullable: true),
                    minutes_regardees = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: true),
                    duree_moyenne_vue_s = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    pourcentage_moyen_vu = table.Column<decimal>(type: "decimal(9,4)", precision: 9, scale: 4, nullable: true),
                    abonnes_gagnes = table.Column<long>(type: "bigint", nullable: true),
                    abonnes_perdus = table.Column<long>(type: "bigint", nullable: true),
                    jaime = table.Column<long>(type: "bigint", nullable: true),
                    commentaires = table.Column<long>(type: "bigint", nullable: true),
                    partages = table.Column<long>(type: "bigint", nullable: true),
                    sources = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    releve_le = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReseauAnalytiqueJour", x => x.id);
                    table.ForeignKey(
                        name: "FK_ReseauAnalytiqueJour_ReseauElement_element_id",
                        column: x => x.element_id,
                        principalTable: "ReseauElement",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ReseauCompteAnalytiqueJour",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    compte_id = table.Column<int>(type: "int", nullable: false),
                    jour = table.Column<DateOnly>(type: "date", nullable: false),
                    vues = table.Column<long>(type: "bigint", nullable: true),
                    minutes_regardees = table.Column<decimal>(type: "decimal(14,2)", precision: 14, scale: 2, nullable: true),
                    duree_moyenne_vue_s = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: true),
                    abonnes_gagnes = table.Column<long>(type: "bigint", nullable: true),
                    abonnes_perdus = table.Column<long>(type: "bigint", nullable: true),
                    vues_totales = table.Column<long>(type: "bigint", nullable: true),
                    releve_le = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ReseauCompteAnalytiqueJour", x => x.id);
                    table.ForeignKey(
                        name: "FK_ReseauCompteAnalytiqueJour_ReseauCompte_compte_id",
                        column: x => x.compte_id,
                        principalTable: "ReseauCompte",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ReseauAnalytiqueJour_element_id_jour",
                table: "ReseauAnalytiqueJour",
                columns: new[] { "element_id", "jour" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ReseauCompteAnalytiqueJour_compte_id_jour",
                table: "ReseauCompteAnalytiqueJour",
                columns: new[] { "compte_id", "jour" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ReseauAnalytiqueJour");

            migrationBuilder.DropTable(
                name: "ReseauCompteAnalytiqueJour");
        }
    }
}
