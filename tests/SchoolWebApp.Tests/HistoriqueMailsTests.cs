using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Repositories;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>L'historique des courriels envoyés — Camara, le 06/12/2026.</summary>
    public class HistoriqueMailsTests
    {
        private static (ServiceEmailJournal Service, Mock<IServiceEmail> Interne, Mock<IJournalMailRepository> Journal) Preparer()
        {
            var interne = new Mock<IServiceEmail>();
            interne.Setup(s => s.RendreAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IDictionary<string, string>>()))
                .ReturnsAsync("<html>courriel</html>");
            var journal = new Mock<IJournalMailRepository>();
            return (new ServiceEmailJournal(interne.Object, journal.Object, NullLogger<ServiceEmailJournal>.Instance), interne, journal);
        }

        private static readonly Dictionary<string, string> Valeurs = new() { ["titre"] = "x" };

        [Fact]
        public async Task Un_courriel_parti_est_note_avec_son_apercu()
        {
            var (service, interne, journal) = Preparer();
            interne.Setup(s => s.EnvoyerAsync("a@exemple.test", "Bilan", "bilan", Valeurs, It.IsAny<CancellationToken>())).ReturnsAsync(true);

            Assert.True(await service.EnvoyerAsync("a@exemple.test", "Bilan", "bilan", Valeurs));

            journal.Verify(j => j.NoterAsync(It.IsAny<DateTime>(), "a@exemple.test", "Bilan", "bilan", false,
                "<html>courriel</html>", It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Un_courriel_rate_n_est_pas_note()
        {
            var (service, interne, journal) = Preparer();
            interne.Setup(s => s.EnvoyerAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

            Assert.False(await service.EnvoyerAsync("a@exemple.test", "Bilan", "bilan", Valeurs));

            journal.VerifyNoOtherCalls();
        }

        [Fact]
        public async Task Une_panne_de_l_historique_ne_bloque_pas_l_envoi()
        {
            var (service, interne, journal) = Preparer();
            interne.Setup(s => s.EnvoyerAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
            journal.Setup(j => j.NoterAsync(It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("base"));

            Assert.True(await service.EnvoyerAsync("a@exemple.test", "Bilan", "bilan", Valeurs));
        }

        [Fact]
        public async Task Une_diffusion_note_chaque_destinataire_et_les_copies()
        {
            var (service, interne, journal) = Preparer();
            interne.Setup(s => s.DiffuserAsync(It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<IDictionary<string, string>>(), null, null, null, It.IsAny<CancellationToken>(), null,
                    It.IsAny<IReadOnlyList<string>?>(), It.IsAny<IReadOnlyList<string>?>(), null))
                .ReturnsAsync(new ResultatDiffusion(1, 0));

            await service.DiffuserAsync(["parent@exemple.test"], "Noël", "diffusion", Valeurs, copies: ["copie@exemple.test"]);

            journal.Verify(j => j.NoterAsync(It.IsAny<DateTime>(), "parent@exemple.test", "Noël", "diffusion", false,
                It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
            journal.Verify(j => j.NoterAsync(It.IsAny<DateTime>(), "copie@exemple.test", "Noël", "diffusion", true,
                It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Une_diffusion_avec_des_echecs_n_est_pas_notee()
        {
            var (service, interne, journal) = Preparer();
            interne.Setup(s => s.DiffuserAsync(It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<IDictionary<string, string>>(), null, null, null, It.IsAny<CancellationToken>(), null, null, null, null))
                .ReturnsAsync(new ResultatDiffusion(1, 1));

            await service.DiffuserAsync(["a@exemple.test", "b@exemple.test"], "Noël", "diffusion", Valeurs);

            journal.VerifyNoOtherCalls();
        }

        [Fact]
        public void Le_contenu_compresse_se_relit_a_l_identique()
        {
            const string html = "<html><body>Bonjour Camille, éàü 😀</body></html>";
            Assert.Equal(html, JournalMailRepository.Decompresser(JournalMailRepository.Compresser(html)));
        }
    }
}
