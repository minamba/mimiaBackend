using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LA RELANCE « ESSAI PAS ENCORE COMMENCÉ », TRADUCTION SQL SERVER : la requête de la cible et la recherche du template à
    /// adopter se traduisent en SQL (la base en mémoire ne le vérifie pas). `ToQueryString` : aucune connexion ouverte.
    /// </summary>
    public class RelanceEssaiNonCommenceDepotTests
    {
        private static SchoolWebAppDatabaseContext Contexte() =>
            new(new DbContextOptionsBuilder<SchoolWebAppDatabaseContext>()
                .UseSqlServer("Server=aucun.invalid;Database=SCHOOL_Database_Test;TrustServerCertificate=True;").Options);

        [Fact]
        public void La_cible_se_traduit_en_SQL()
        {
            using var c = Contexte();
            var maintenant = DateTime.UtcNow;
            var sql = new EnvoiAutomatiqueRepository(c).RequeteEssaiNonCommence(
                maintenant.AddDays(-6), maintenant, RelanceEssaiNonCommence.Objets, ["adam@exemple.invalid"], maintenant).ToQueryString();

            Assert.Contains("[JournalMail]", sql);
            Assert.Contains("[Conversation]", sql);
            Assert.Contains("[DesabonnementMail]", sql);
            Assert.Contains("[MailBanni]", sql);
            Assert.Contains("LIKE", sql); // enfant « Test »
            if (Environment.GetEnvironmentVariable("MIMIA_TEST_SQL") is { Length: > 0 } fichier) File.WriteAllText(fichier, sql);
        }

        [Fact]
        public void La_recherche_du_template_se_traduit_en_SQL()
        {
            using var c = Contexte();
            var m = RelanceEssaiNonCommence.MarqueurAvecEnfant;
            var sql = c.ModelesMail.Where(x => x.Code == null && x.Texte.Contains(m)).OrderByDescending(x => x.Id).ToQueryString();
            Assert.Contains("LIKE", sql);
        }
    }
}
