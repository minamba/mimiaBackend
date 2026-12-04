using System.Runtime.CompilerServices;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using SchoolWebApp.Api.Builders;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Request;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #128 (retest d'Adam, 04/12/2026) : coupure 0,5 s après l'envoi, le serveur produit la réponse pendant la coupure,
    /// l'écran relance le même message → user 13441 / assistant 13442 puis user 13443 / assistant 13444 identiques.
    /// Un nouvel essai du même envoi (même identifiant) doit REJOUER la réponse, sans rien enregistrer ni payer.
    /// </summary>
    [Collection("BattementFluxSse")] // partage les réglages statiques du contrôleur
    public class EnvoisIdempotentsTests
    {
        private static T Sans<T>() where T : class => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

        // ---- Le registre seul ----

        [Fact]
        public void Premier_inscrit_puis_rejoue_au_second()
        {
            var envois = new EnvoisIdempotents();
            Assert.Null(envois.Inscrire(68, "a"));
            Assert.Equal(EnvoisIdempotents.Etat.EnCours, envois.EtatDe(68, "a"));

            var second = envois.Inscrire(68, "a");
            Assert.NotNull(second);
            Assert.False(second!.IsCompleted);

            envois.Terminer(68, "a", new EnvoisIdempotents.Reponse("Oui, exactement", false, null, null));
            Assert.Equal("Oui, exactement", second.Result!.Texte);
            Assert.Equal(EnvoisIdempotents.Etat.Fini, envois.EtatDe(68, "a"));
        }

        [Fact]
        public void Un_echec_libere_l_envoi_et_l_etat_redevient_inconnu()
        {
            var envois = new EnvoisIdempotents();
            envois.Inscrire(68, "a");
            var second = envois.Inscrire(68, "a")!;
            envois.Abandonner(68, "a");

            Assert.Null(second.Result);
            Assert.Equal(EnvoisIdempotents.Etat.Inconnu, envois.EtatDe(68, "a"));
            Assert.Null(envois.Inscrire(68, "a")); // l'essai suivant génère
        }

        [Fact]
        public void Autre_conversation_ou_autre_identifiant_ne_rejoue_rien()
        {
            var envois = new EnvoisIdempotents();
            envois.Inscrire(68, "a");
            envois.Terminer(68, "a", new EnvoisIdempotents.Reponse("x", false, null, null));
            Assert.Null(envois.Inscrire(69, "a"));
            Assert.Null(envois.Inscrire(68, "b"));
        }

        [Fact]
        public void Un_envoi_fini_est_oublie_apres_10_minutes_mais_jamais_un_envoi_en_cours()
        {
            var maintenant = new DateTime(2026, 12, 4, 5, 9, 6, DateTimeKind.Utc);
            var envois = new EnvoisIdempotents(() => maintenant);
            envois.Inscrire(68, "fini");
            envois.Terminer(68, "fini", new EnvoisIdempotents.Reponse("x", false, null, null));
            envois.Inscrire(68, "long");

            maintenant = maintenant.AddMinutes(11);
            Assert.Equal(EnvoisIdempotents.Etat.Inconnu, envois.EtatDe(68, "fini"));
            Assert.Equal(EnvoisIdempotents.Etat.EnCours, envois.EtatDe(68, "long"));
        }

        [Theory]
        [InlineData(null, false)]
        [InlineData("", false)]
        [InlineData("  ", false)]
        [InlineData("2f1c7a0e-5b1d-4f4e-9c2a-0e6b3d1a9f10", true)]
        public void Identifiant_valide(string? id, bool attendu) => Assert.Equal(attendu, EnvoisIdempotents.Valide(id));

        [Fact]
        public void Identifiant_trop_long_ignore() => Assert.False(EnvoisIdempotents.Valide(new string('x', 65)));

        // ---- Le contrôleur : le scénario exact d'Adam ----

        private sealed class Banc
        {
            public int Generations;
            public readonly Mock<IChatViewModelBuilder> Builder = new();
            public TaskCompletionSource? Bloquer;

            public Banc()
            {
                Builder.Setup(b => b.VerifierQuotaAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(VerdictQuota.Ok(60));
                Builder.Setup(b => b.EcheanceAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync((EcheanceForfait?)null);
                Builder.Setup(b => b.StreamReponseAsync(
                        It.IsAny<int>(), It.IsAny<string>(), It.IsAny<IReadOnlyList<int>>(), It.IsAny<int?>(),
                        It.IsAny<string?>(), It.IsAny<bool?>(), It.IsAny<CancellationToken>(),
                        It.IsAny<IReadOnlyList<string>?>(), It.IsAny<VerdictDuTour?>(), It.IsAny<bool>()))
                    .Returns(() => Reponse());
            }

            private async IAsyncEnumerable<string> Reponse()
            {
                Interlocked.Increment(ref Generations);
                yield return "Oui, exactement, Adam ! ";
                if (Bloquer is not null) await Bloquer.Task;
                yield return "« Mi padre es alto ».";
            }

            public async Task<string> PosterAsync(string? envoiId, string auteur = "eleve-1")
            {
                var controleur = new ConversationsController(
                    Builder.Object,
                    Sans<SchoolWebApp.Api.Workers.ReveilDocuments>(),
                    Sans<SchoolWebApp.Api.Services.ScanMobile.JetonsScanMobile>(),
                    NullLogger<ConversationsController>.Instance);

                var reglages = new Mock<IReglageRepository>();
                reglages.Setup(r => r.EstActifAsync(It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(false);
                var services = new ServiceCollection().AddSingleton(reglages.Object).BuildServiceProvider();

                var http = new DefaultHttpContext { RequestServices = services };
                http.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", auteur) }, "test"));
                var corps = new MemoryStream();
                http.Response.Body = corps;
                controleur.ControllerContext = new ControllerContext(new ActionContext(
                    http, new RouteData(), new Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor()));

                await controleur.EnvoyerMessage(68, new EnvoyerMessageRequest
                {
                    Contenu = "Test Adam coupure 2 : parce que c'est un trait de caractère",
                    EnvoiId = envoiId,
                });
                return Encoding.UTF8.GetString(corps.ToArray());
            }
        }

        private static async Task AvecRegistreNeuf(Func<Task> test)
        {
            var avant = ConversationsController.Envois;
            ConversationsController.Envois = new EnvoisIdempotents();
            try { await test(); }
            finally { ConversationsController.Envois = avant; }
        }

        private static string Texte(string flux) => string.Concat(flux.Split("\n\n")
            .Where(l => l.StartsWith("data: {\"type\":\"delta\""))
            .Select(l => System.Text.Json.JsonDocument.Parse(l["data: ".Length..]).RootElement.GetProperty("texte").GetString()));

        [Fact]
        public Task Scenario_Adam_la_reponse_produite_pendant_la_coupure_est_rejouee_sans_2e_generation() => AvecRegistreNeuf(async () =>
        {
            var banc = new Banc();

            // 1er POST : le serveur produit la réponse (le navigateur ne la reçoit jamais : réseau coupé).
            var perdu = await banc.PosterAsync("envoi-13441");
            // Retour du réseau : le nouvel essai repart avec le MÊME identifiant.
            var rejoue = await banc.PosterAsync("envoi-13441");

            Assert.Equal(1, banc.Generations); // 0 jeton payé deux fois, 1 seul message élève enregistré par le builder
            Assert.Equal(Texte(perdu), Texte(rejoue));
            Assert.EndsWith("data: {\"type\":\"fin\"}\n\n", rejoue);
        });

        [Fact]
        public Task Le_nouvel_essai_arrive_pendant_la_generation_attend_puis_rejoue() => AvecRegistreNeuf(async () =>
        {
            var banc = new Banc { Bloquer = new TaskCompletionSource() };

            var premier = banc.PosterAsync("envoi-x");
            await Task.Delay(100);
            var second = banc.PosterAsync("envoi-x");
            await Task.Delay(100);
            Assert.False(second.IsCompleted); // il attend, il ne génère pas
            banc.Bloquer.SetResult();

            var (p, s) = (await premier, await second);
            Assert.Equal(1, banc.Generations);
            Assert.Equal("Oui, exactement, Adam ! « Mi padre es alto ».", Texte(s));
            Assert.Equal(Texte(p), Texte(s));
        });

        [Fact]
        public Task Deux_messages_differents_generent_deux_fois() => AvecRegistreNeuf(async () =>
        {
            var banc = new Banc();
            await banc.PosterAsync("envoi-1");
            await banc.PosterAsync("envoi-2");
            Assert.Equal(2, banc.Generations);
        });

        [Fact]
        public Task Sans_identifiant_comportement_inchange() => AvecRegistreNeuf(async () =>
        {
            var banc = new Banc();
            await banc.PosterAsync(null);
            await banc.PosterAsync(null);
            Assert.Equal(2, banc.Generations);
        });

        [Fact]
        public Task Le_meme_identifiant_d_un_autre_compte_ne_rejoue_rien() => AvecRegistreNeuf(async () =>
        {
            var banc = new Banc();
            await banc.PosterAsync("envoi-1", "eleve-1");
            await banc.PosterAsync("envoi-1", "eleve-2");
            Assert.Equal(2, banc.Generations);
        });

        [Fact]
        public Task Un_premier_essai_en_echec_laisse_le_suivant_generer() => AvecRegistreNeuf(async () =>
        {
            var banc = new Banc();
            banc.Builder.SetupSequence(b => b.VerifierQuotaAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ThrowsAsync(new InvalidOperationException("base indisponible"))
                .ReturnsAsync(VerdictQuota.Ok(60));

            var echec = await banc.PosterAsync("envoi-1");
            Assert.Contains("\"type\":\"erreur\"", echec);
            await banc.PosterAsync("envoi-1");
            Assert.Equal(1, banc.Generations);
            Assert.Equal(EnvoisIdempotents.Etat.Fini,
                ConversationsController.Envois.EtatDe(68, "eleve-1|envoi-1"));
        });
    }
}
