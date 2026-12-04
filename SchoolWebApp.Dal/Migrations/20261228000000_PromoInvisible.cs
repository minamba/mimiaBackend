using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <summary>
    /// INVISIBLE MAIS PRÉSENT — Camara, le 01/12/2026 : un bandeau promotionnel peut garder sa place sur l'accueil sans se
    /// voir, pour laisser voir le fond d'une saison qui porte déjà son affiche (Cyber Week).
    /// </summary>
    /// <remarks>ÉCRITE À LA MAIN, Designer copié du snapshot complété, comme les précédentes.</remarks>
    public partial class PromoInvisible : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "invisible",
                table: "BandeauPromo",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "invisible", table: "BandeauPromo");
        }
    }
}
