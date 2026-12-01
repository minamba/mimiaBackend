using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.Dal.Migrations
{
    /// <summary>
    /// LES REPÈRES PUBLICITAIRES DES PARENTS — Camara, le 01/12/2026 : l'identifiant du pixel Meta (<c>_fbp</c>, <c>_fbc</c>)
    /// et le type de navigateur d'un parent qui a accepté la publicité, pour signaler à Meta, depuis le serveur, l'ouverture
    /// de son essai et de son abonnement. Une ligne par parent, effacée avec le compte (cascade), à l'abonnement signalé,
    /// ou au bout de 90 jours.
    /// </summary>
    /// <remarks>ÉCRITE À LA MAIN, Designer copié du snapshot complété, comme les précédentes.</remarks>
    public partial class ReperesMeta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RepereMetaParent",
                columns: table => new
                {
                    parent_id = table.Column<int>(type: "int", nullable: false),
                    fbp = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    fbc = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    navigateur = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    releve_le = table.Column<DateTime>(type: "datetime2", nullable: false),
                    essai_envoye_le = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RepereMetaParent", x => x.parent_id);
                    table.ForeignKey(
                        name: "FK_RepereMetaParent_Parent_parent_id",
                        column: x => x.parent_id,
                        principalTable: "Parent",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "RepereMetaParent");
        }
    }
}
