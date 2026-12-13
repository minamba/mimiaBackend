using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.IdentityServer.Services;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LES MAILS DE L'IDENTITÉ AU JOURNAL (13/12/2026, oui 7231 point 4) : noté après un envoi réussi, jamais après un échec,
    /// jamais bloquant, et SANS le contenu des courriels qui portent un jeton (confirmation, mot de passe).
    /// </summary>
    public class JournalMailIdentiteTests
    {
        private sealed class JournalFactice : IJournalMailIdentite
        {
            public List<(string Destinataire, string Sujet, string Gabarit, string? Html)> Lignes { get; } = [];
            public bool Panne { get; init; }

            public Task NoterAsync(DateTime dateEnvoiUtc, string destinataire, string sujet, string gabarit, string? html, CancellationToken ct)
            {
                if (Panne) throw new InvalidOperationException("base injoignable");
                Lignes.Add((destinataire, sujet, gabarit, html));
                return Task.CompletedTask;
            }
        }

        private static (ServiceEmailJournalIdentite Service, JournalFactice Journal) Construire(bool envoiReussi = true, bool panne = false)
        {
            var interne = new Mock<IServiceEmail>();
            interne.Setup(e => e.EnvoyerAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(envoiReussi);
            interne.Setup(e => e.RendreAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IDictionary<string, string>>()))
                .ReturnsAsync("<html>lien secret https://auth.mimia.fr/Account/ConfirmEmail?code=JETON</html>");
            var journal = new JournalFactice { Panne = panne };
            return (new ServiceEmailJournalIdentite(interne.Object, journal, NullLogger<ServiceEmailJournalIdentite>.Instance), journal);
        }

        [Fact]
        public async Task Envoi_reussi_note_sans_contenu_pour_un_lien_secret()
        {
            var (service, journal) = Construire();
            Assert.True(await service.EnvoyerAsync("a@famille.fr", "Confirmez votre adresse — Mimia", "confirmation", new Dictionary<string, string>()));
            Assert.True(await service.EnvoyerAsync("a@famille.fr", "Réinitialiser votre mot de passe Mimia", "reinitialisation", new Dictionary<string, string>()));

            Assert.Equal(2, journal.Lignes.Count);
            Assert.All(journal.Lignes, l => Assert.Null(l.Html)); // jamais le jeton dans l'historique
            Assert.Equal("confirmation", journal.Lignes[0].Gabarit);
        }

        [Fact]
        public async Task Courriel_sans_jeton_garde_son_apercu()
        {
            var (service, journal) = Construire();
            await service.EnvoyerAsync("a@famille.fr", "Votre compte Mimia utilise Google", "compte-google", new Dictionary<string, string>());
            Assert.NotNull(Assert.Single(journal.Lignes).Html);
        }

        [Fact]
        public async Task Echec_d_envoi_rien_n_est_note_et_panne_du_journal_non_bloquante()
        {
            var (echec, j1) = Construire(envoiReussi: false);
            Assert.False(await echec.EnvoyerAsync("a@famille.fr", "Confirmez votre adresse — Mimia", "confirmation", new Dictionary<string, string>()));
            Assert.Empty(j1.Lignes);

            var (panne, _) = Construire(panne: true);
            Assert.True(await panne.EnvoyerAsync("a@famille.fr", "Confirmez votre adresse — Mimia", "confirmation", new Dictionary<string, string>()));
        }

        [Fact]
        public void Requete_sql_parent_retrouve_par_l_adresse()
        {
            Assert.Contains("INSERT INTO JournalMail", JournalMailIdentiteSql.Requete);
            Assert.Contains("(SELECT TOP 1 id FROM Parent WHERE mail = @dest ORDER BY id)", JournalMailIdentiteSql.Requete);
            Assert.Contains("en_copie", JournalMailIdentiteSql.Requete);
        }
    }
}
