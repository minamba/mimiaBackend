using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <inheritdoc />
    public partial class CadeauAvis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CadeauAvis",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    parent_id = table.Column<int>(type: "int", nullable: false),
                    statut = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    minutes = table.Column<int>(type: "int", nullable: false),
                    cree_le = table.Column<DateTime>(type: "datetime2", nullable: false),
                    credite_le = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CadeauAvis", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CadeauAvis_parent_id",
                table: "CadeauAvis",
                column: "parent_id",
                unique: true);

            // PAS DE RÉTROACTIVITÉ (Min's, 07/12/2026) : les parents qui ont DÉJÀ un avis à la mise en ligne sont marqués
            // « Anterieur » (0 minute) ; ni une modification ni un « retirer puis réécrire » ne leur donnera l'heure.
            migrationBuilder.Sql(
                "INSERT INTO [CadeauAvis] ([parent_id], [statut], [minutes], [cree_le]) " +
                "SELECT DISTINCT [parent_id], N'Anterieur', 0, SYSUTCDATETIME() FROM [AvisClient];");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CadeauAvis");
        }
    }
}
