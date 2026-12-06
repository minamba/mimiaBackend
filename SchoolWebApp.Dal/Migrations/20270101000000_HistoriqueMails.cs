using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <inheritdoc />
    public partial class HistoriqueMails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "JournalMail",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    date_envoi = table.Column<DateTime>(type: "datetime2", nullable: false),
                    destinataire = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: false),
                    parent_id = table.Column<int>(type: "int", nullable: true),
                    sujet = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    gabarit = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    en_copie = table.Column<bool>(type: "bit", nullable: false),
                    fichier = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    contenu = table.Column<byte[]>(type: "varbinary(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JournalMail", x => x.id);
                    table.ForeignKey(
                        name: "FK_JournalMail_Parent_parent_id",
                        column: x => x.parent_id,
                        principalTable: "Parent",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JournalMail_date_envoi",
                table: "JournalMail",
                column: "date_envoi");

            migrationBuilder.CreateIndex(
                name: "IX_JournalMail_parent_id",
                table: "JournalMail",
                column: "parent_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "JournalMail");
        }
    }
}
