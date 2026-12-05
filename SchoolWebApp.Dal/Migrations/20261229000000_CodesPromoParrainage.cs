using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <summary>
    /// CODES PROMO ET PARRAINAGE — Camara, le 05/12/2026. Quatre tables neuves, rien d'existant n'est touché.
    /// </summary>
    /// <remarks>Générée par `migrations add` (relue : seulement ces quatre tables), puis datée après les précédentes.</remarks>
    public partial class CodesPromoParrainage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CodeParrainage",
                columns: table => new
                {
                    parent_id = table.Column<int>(type: "int", nullable: false),
                    code = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    date_creation = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CodeParrainage", x => x.parent_id);
                    table.ForeignKey(
                        name: "FK_CodeParrainage_Parent_parent_id",
                        column: x => x.parent_id,
                        principalTable: "Parent",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CodePromo",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    pourcentage = table.Column<int>(type: "int", nullable: false),
                    duree = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    duree_mois = table.Column<int>(type: "int", nullable: true),
                    expire_le = table.Column<DateTime>(type: "datetime2", nullable: true),
                    portee = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    formules = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    parent_id = table.Column<int>(type: "int", nullable: true),
                    actif = table.Column<bool>(type: "bit", nullable: false),
                    date_creation = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CodePromo", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "Parrainage",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    parrain_id = table.Column<int>(type: "int", nullable: false),
                    filleul_id = table.Column<int>(type: "int", nullable: false),
                    pourcentage_filleul = table.Column<int>(type: "int", nullable: false),
                    pourcentage_parrain = table.Column<int>(type: "int", nullable: false),
                    reduction_restante = table.Column<int>(type: "int", nullable: false),
                    date_recompense = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Parrainage", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "UtilisationCodePromo",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    code_promo_id = table.Column<int>(type: "int", nullable: false),
                    parent_id = table.Column<int>(type: "int", nullable: false),
                    date_utilisation = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UtilisationCodePromo", x => x.id);
                    table.ForeignKey(
                        name: "FK_UtilisationCodePromo_CodePromo_code_promo_id",
                        column: x => x.code_promo_id,
                        principalTable: "CodePromo",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UtilisationCodePromo_Parent_parent_id",
                        column: x => x.parent_id,
                        principalTable: "Parent",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CodeParrainage_code",
                table: "CodeParrainage",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CodePromo_code",
                table: "CodePromo",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Parrainage_filleul_id",
                table: "Parrainage",
                column: "filleul_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Parrainage_parrain_id",
                table: "Parrainage",
                column: "parrain_id");

            migrationBuilder.CreateIndex(
                name: "IX_UtilisationCodePromo_code_promo_id_parent_id",
                table: "UtilisationCodePromo",
                columns: new[] { "code_promo_id", "parent_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UtilisationCodePromo_parent_id",
                table: "UtilisationCodePromo",
                column: "parent_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CodeParrainage");

            migrationBuilder.DropTable(
                name: "Parrainage");

            migrationBuilder.DropTable(
                name: "UtilisationCodePromo");

            migrationBuilder.DropTable(
                name: "CodePromo");
        }
    }
}
