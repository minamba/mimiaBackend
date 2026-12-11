using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SchoolWebApp.IdentityServer.Migrations
{
    /// <summary>
    /// LA PETITE TABLE DES RELANCES DE CONFIRMATION (11/12/2026) — une ligne par compte suivi, aucune colonne ni
    /// écriture dans AspNetUsers. Plus la ligne « mise en service », datée de l'heure où cette migration tourne
    /// (la mise en production) : seuls les comptes créés après seront relancés, aucun rattrapage.
    /// </summary>
    public partial class RelancesConfirmation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RelancesConfirmation",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Relances = table.Column<int>(type: "int", nullable: false),
                    DerniereRelance = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DernierLien = table.Column<DateTime>(type: "datetime2", nullable: true),
                    SuiviDepuis = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RelancesConfirmation", x => x.UserId);
                });

            migrationBuilder.Sql(
                "INSERT INTO [RelancesConfirmation] ([UserId], [Relances], [SuiviDepuis]) "
                + "VALUES (N'__mise-en-service__', 0, SYSUTCDATETIME());");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RelancesConfirmation");
        }
    }
}
