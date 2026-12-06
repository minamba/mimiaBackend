using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <inheritdoc />
    public partial class DemandeAvis : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DemandeAvis",
                columns: table => new
                {
                    parent_id = table.Column<int>(type: "int", nullable: false),
                    nombre = table.Column<int>(type: "int", nullable: false),
                    derniere_le = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ne_plus_demander = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DemandeAvis", x => x.parent_id);
                    table.ForeignKey(
                        name: "FK_DemandeAvis_Parent_parent_id",
                        column: x => x.parent_id,
                        principalTable: "Parent",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DemandeAvis");
        }
    }
}
