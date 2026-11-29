using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <summary>
    /// UNE DATE PAR MATIÈRE D'EXAMEN BLANC — Camara, le 28/11/2026 : « quand on ajoute plusieurs matières, pour chaque
    /// matière du bloc une date différente ». Un brevet blanc tient souvent sur deux jours. NULL = la matière suit la
    /// date et l'heure de l'examen blanc : tous les examens blancs existants restent tels quels.
    /// </summary>
    /// <remarks>ÉCRITE À LA MAIN, Designer copié de la précédente et complété, comme le snapshot.</remarks>
    public partial class ExamensBlancsDateParMatiere : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "date_epreuve",
                table: "ExamenBlancMatiere",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<TimeSpan>(
                name: "heure_epreuve",
                table: "ExamenBlancMatiere",
                type: "time",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "heure_epreuve", table: "ExamenBlancMatiere");
            migrationBuilder.DropColumn(name: "date_epreuve", table: "ExamenBlancMatiere");
        }
    }
}
