using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <inheritdoc />
    public partial class CalendrierPublications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PublicationPrevue",
                columns: table => new
                {
                    id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    code = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    reseau = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    format = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    titre = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    prevu_le = table.Column<DateTime>(type: "datetime2", nullable: false),
                    statut = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    legende = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    lien_visuel = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    responsable = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    notes = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    lien = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    id_externe = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    publie_le = table.Column<DateTime>(type: "datetime2", nullable: true),
                    cree_le = table.Column<DateTime>(type: "datetime2", nullable: false),
                    maj_le = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PublicationPrevue", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PublicationPrevue_code",
                table: "PublicationPrevue",
                column: "code",
                unique: true,
                filter: "[code] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PublicationPrevue_prevu_le",
                table: "PublicationPrevue",
                column: "prevu_le");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PublicationPrevue");
        }
    }
}
