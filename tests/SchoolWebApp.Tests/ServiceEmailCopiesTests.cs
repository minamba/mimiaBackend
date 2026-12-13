using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Repositories;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>Les adresses en copie reçoivent tous les courriels de l'API (Camara, 13/12/2026).</summary>
    public class ServiceEmailCopiesTests
    {
        private static readonly Dictionary<string, string> Valeurs = new();

        private static (ServiceEmailCopies Service, Mock<IServiceEmail> Interne) Construire(
            Dictionary<string, string[]> copiesParCompte)
        {
            var interne = new Mock<IServiceEmail>();
            interne.Setup(s => s.EnvoyerAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            interne.Setup(s => s.DiffuserAsync(It.IsAny<IReadOnlyList<string>>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<IDictionary<string, string>>(), It.IsAny<IReadOnlyList<PieceMail>?>(),
                    It.IsAny<IReadOnlyList<PieceMail>?>(), It.IsAny<IProgress<int>?>(), It.IsAny<CancellationToken>(),
                    It.IsAny<Expediteur?>(), It.IsAny<IReadOnlyList<string>?>(), It.IsAny<IReadOnlyList<string>?>(),
                    It.IsAny<IReadOnlyDictionary<string, string>?>()))
                .ReturnsAsync((IReadOnlyList<string> d, string _, string _, IDictionary<string, string> _,
                        IReadOnlyList<PieceMail>? _, IReadOnlyList<PieceMail>? _, IProgress<int>? _, CancellationToken _,
                        Expediteur? _, IReadOnlyList<string>? _, IReadOnlyList<string>? _,
                        IReadOnlyDictionary<string, string>? _) => new ResultatDiffusion(d.Count, 0));

            var parents = new Mock<IParentRepository>();
            parents.Setup(p => p.GetAdressesCopieParMailAsync(It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IReadOnlyCollection<string> mails, CancellationToken _) =>
                    (IReadOnlyDictionary<string, string[]>)copiesParCompte
                        .Where(c => mails.Any(m => m.Trim().ToLowerInvariant() == c.Key))
                        .ToDictionary(c => c.Key, c => c.Value));

            return (new ServiceEmailCopies(interne.Object, parents.Object, NullLogger<ServiceEmailCopies>.Instance), interne);
        }

        [Fact]
        public async Task Un_courriel_au_compte_part_aussi_a_chaque_copie()
        {
            var (service, interne) = Construire(new() { ["maman@exemple.fr"] = ["papa@exemple.fr", "mamie@exemple.fr"] });

            Assert.True(await service.EnvoyerAsync("Maman@exemple.fr", "Sujet", "bilan", Valeurs));

            interne.Verify(s => s.EnvoyerAsync("Maman@exemple.fr", "Sujet", "bilan", Valeurs, It.IsAny<CancellationToken>()), Times.Once);

            // Les copies : le même courriel, avec la mention de pied des copies (et donc des valeurs à elles).
            foreach (var adresse in new[] { "papa@exemple.fr", "mamie@exemple.fr" })
            {
                interne.Verify(s => s.EnvoyerAsync(adresse, "Sujet", "bilan",
                    It.Is<IDictionary<string, string>>(v => v["mentionPied"] == ServiceEmailCopies.MentionCopie),
                    It.IsAny<CancellationToken>()), Times.Once);
            }
        }

        [Fact]
        public void Une_copie_ne_porte_aucun_lien_de_desinscription()
        {
            var parent = new Dictionary<string, string>
            {
                ["corpsMessage"] = "<p>Promo !</p><p><a href=\"https://mimia.fr/desabonnement?jeton=abc.def\">Se désinscrire</a></p>",
                ["htmlComplet"] = "Lien : https://api.mimia.fr/desabonnement/un-clic?jeton=abc.def fin",
                ["mentionPied"] = "Vous recevez ce message car… <a class=\"x\" href='https://mimia.fr/desabonnement?jeton=z'>ici</a>",
                ["titre"] = "Black Friday",
            };

            var copie = ServiceEmailCopies.PourUneCopie(parent);

            Assert.DoesNotContain(copie.Values, v => v.Contains("desabonnement", StringComparison.OrdinalIgnoreCase));
            Assert.Equal(ServiceEmailCopies.MentionCopie, copie["mentionPied"]);
            Assert.Equal("<p>Promo !</p><p></p>", copie["corpsMessage"]);
            Assert.Equal("Black Friday", copie["titre"]);
            // Le courriel du parent garde son lien.
            Assert.Contains("desabonnement", parent["corpsMessage"]);
        }

        [Fact]
        public async Task En_session_la_copie_part_sans_List_Unsubscribe_et_le_parent_le_garde()
        {
            var (service, interne) = Construire(new() { ["maman@exemple.fr"] = ["papa@exemple.fr"] });
            var session = new Mock<ISessionEnvoi>();
            session.Setup(s => s.EnvoyerAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                    It.IsAny<IDictionary<string, string>>(), It.IsAny<IReadOnlyList<PieceMail>?>(),
                    It.IsAny<IReadOnlyList<PieceMail>?>(), It.IsAny<IReadOnlyDictionary<string, string>?>(),
                    It.IsAny<CancellationToken>()))
                .ReturnsAsync(true);
            interne.Setup(s => s.OuvrirSession()).Returns(session.Object);
            var enTetes = new Dictionary<string, string> { ["List-Unsubscribe"] = "<https://mimia.fr/desabonnement?jeton=a>" };

            await using var ouverte = service.OuvrirSession();
            await ouverte.EnvoyerAsync("maman@exemple.fr", "Offre", "diffusion", Valeurs, null, null, enTetes);

            session.Verify(s => s.EnvoyerAsync("maman@exemple.fr", "Offre", "diffusion", Valeurs, null, null, enTetes,
                It.IsAny<CancellationToken>()), Times.Once);
            session.Verify(s => s.EnvoyerAsync("papa@exemple.fr", "Offre", "diffusion",
                It.Is<IDictionary<string, string>>(v => v["mentionPied"] == ServiceEmailCopies.MentionCopie),
                null, null, null, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Sans_copie_rien_de_plus_ne_part()
        {
            var (service, interne) = Construire(new());

            await service.EnvoyerAsync("seul@exemple.fr", "Sujet", "bilan", Valeurs);

            interne.Verify(s => s.EnvoyerAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<IDictionary<string, string>>(), It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Une_diffusion_sert_les_copies_a_part_et_garde_les_compteurs_des_parents()
        {
            var (service, interne) = Construire(new() { ["a@exemple.fr"] = ["copie-a@exemple.fr", "b@exemple.fr"] });

            var resultat = await service.DiffuserAsync(["a@exemple.fr", "b@exemple.fr"], "Annonce", "diffusion", Valeurs);

            Assert.Equal(2, resultat.Envoyes);
            // « b@ » est déjà dans la liste : seule « copie-a@ » part au second passage, sans Cc ni Cci.
            interne.Verify(s => s.DiffuserAsync(
                It.Is<IReadOnlyList<string>>(l => l.Count == 1 && l[0] == "copie-a@exemple.fr"),
                "Annonce", "diffusion", It.Is<IDictionary<string, string>>(v => v["mentionPied"] == ServiceEmailCopies.MentionCopie),
                null, null, null, It.IsAny<CancellationToken>(), null, null, null, null),
                Times.Once);
        }
    }
}
