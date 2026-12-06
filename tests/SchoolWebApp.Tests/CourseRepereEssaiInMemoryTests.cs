using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Controllers;
using SchoolWebApp.Api.Services.Publicite;
using SchoolWebApp.Api.Utils;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;
using SchoolWebApp.Domain.Services.impl;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// COURSE REPÈRE / ESSAI (06/12/2026, StartTrial perdu du parent 73 à 18h22) : le repère publicitaire et la fiche du
    /// parent (qui ouvre l'essai) arrivent par deux requêtes parallèles. Quel que soit l'ordre, UN SEUL StartTrial part,
    /// avec l'event_id <c>essai-{id}</c>. Base en mémoire (vrais dépôts parent et repère, vrai service CAPI), Meta simulé.
    /// </summary>
    public class CourseRepereEssaiInMemoryTests
    {
        private const string Fbp = "fb.1.1796092107402.932240978936900168";
        private const string Fbc = "fb.1.1796092107402.IwAR2abc-DEF_123";

        private sealed class FauxMeta : HttpMessageHandler
        {
            public List<string> Corps { get; } = new();

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
            {
                Corps.Add(await requete.Content!.ReadAsStringAsync(ct));
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"events_received\":1}") };
            }
        }

        private sealed class FauxReglages : IReglageRepository
        {
            public Task<bool> EstActifAsync(string cle, bool parDefaut = false, CancellationToken ct = default) => Task.FromResult(true);
            public Task DefinirAsync(string cle, bool actif, CancellationToken ct = default) => Task.CompletedTask;
            public Task<string?> LireAsync(string cle, CancellationToken ct = default) => Task.FromResult<string?>(null);
            public Task EcrireAsync(string cle, string valeur, CancellationToken ct = default) => Task.CompletedTask;
            public Task<IReadOnlyDictionary<string, string>> GetTousAsync(CancellationToken ct = default) =>
                Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
        }

        /// <summary>Un monde : une base en mémoire, un Meta simulé, et l'état d'essai partagé par les deux requêtes.</summary>
        private sealed class Monde
        {
            public Func<ContexteEnMemoire> Base { get; } = ContexteEnMemoire.Fabrique();
            public FauxMeta Meta { get; } = new();
            public EtatQuota? Essai { get; set; }

            /// <summary>Le service CAPI d'UNE requête (son propre contexte, comme en prod).</summary>
            public ConversionsMetaService Conversions() => new(
                new HttpClient(Meta), new RepereMetaRepository(Base()), new FauxReglages(),
                Options.Create(new OptionsMeta { JetonConversions = "jeton-de-test" }),
                NullLogger<ConversionsMetaService>.Instance);

            public Mock<IAbonnementRepository> Abonnements(Func<Task>? pendantLOuverture = null)
            {
                var abonnements = new Mock<IAbonnementRepository>();
                abonnements.Setup(a => a.GetEtatQuotaAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .ReturnsAsync(() => Essai);
                abonnements.Setup(a => a.OuvrirEssaiAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
                    .Returns(async () =>
                    {
                        // La fiche est écrite, l'essai pas encore : c'est la fenêtre de 4 ms du 06/12.
                        if (pendantLOuverture is not null) await pendantLOuverture();
                        Essai = new EtatQuota { EstEssai = true, PeriodeDebut = DateTime.UtcNow };
                        return Essai;
                    });
                return abonnements;
            }

            /// <summary>La requête de la fiche (première connexion) : ParentService avec le signal branché.</summary>
            public ParentService Fiche(Mock<IAbonnementRepository> abonnements, ISignalEssaiOuvert? signal = null) => new(
                new ParentRepository(Base()), abonnements.Object, NullLogger<ParentService>.Instance,
                signal ?? new SignalEssaiOuvert(Conversions()));

            /// <summary>La requête du repère (POST /parents/moi/publicite), sur la fiche déjà créée.</summary>
            public async Task<IActionResult> Repere(int parentId)
            {
                var resolver = new Mock<IChatContexteResolver>();
                resolver.Setup(r => r.ResoudreParentAsync()).ReturnsAsync(new Parent { Id = parentId, IdentityUserId = "x" });
                var controleur = new RepereMetaController(new RepereMetaRepository(Base()), resolver.Object, NullLogger<RepereMetaController>.Instance)
                {
                    ControllerContext = new ControllerContext { HttpContext = new Microsoft.AspNetCore.Http.DefaultHttpContext() },
                };
                return await controleur.Enregistrer(new(Fbp, Fbc, "Mozilla/5.0 test"), Abonnements().Object, Conversions(), default);
            }

            public RepereMeta? RepereEnBase(int parentId) => new RepereMetaRepository(Base()).GetAsync(parentId).GetAwaiter().GetResult();
        }

        private static void UnSeulStartTrial(Monde monde, int parentId)
        {
            var corps = Assert.Single(monde.Meta.Corps);
            Assert.Contains("\"event_name\":\"StartTrial\"", corps);
            Assert.Contains($"\"event_id\":\"essai-{parentId}\"", corps);
            Assert.Contains(Fbc, corps);
            Assert.NotNull(monde.RepereEnBase(parentId)!.EssaiEnvoyeLe);
        }

        [Fact]
        public async Task Repere_puis_essai_le_cas_du_parent_73_le_StartTrial_part_avec_l_essai()
        {
            var monde = new Monde();
            int parentId = 0;
            IActionResult? reponseRepere = null;

            // Le repère arrive pendant la création : fiche écrite, essai pas encore ouvert.
            var abonnements = monde.Abonnements(async () =>
            {
                parentId = (await new ParentRepository(monde.Base()).GetParentByIdentityUserIdAsync("course-1"))!.Id;
                reponseRepere = await monde.Repere(parentId);
            });

            var parent = await monde.Fiche(abonnements).GetOrCreateAsync("course-1", null, null, null);

            Assert.Equal(parent.Id, parentId);
            Assert.IsType<NoContentResult>(reponseRepere); // le repère n'a pas vu d'essai : avant le correctif, rien ne partait
            UnSeulStartTrial(monde, parent.Id);           // c'est l'essai qui l'envoie
        }

        [Fact]
        public async Task Essai_puis_repere_le_StartTrial_part_avec_le_repere_et_pas_avec_l_essai()
        {
            var monde = new Monde();

            var parent = await monde.Fiche(monde.Abonnements()).GetOrCreateAsync("course-2", null, null, null);
            Assert.Empty(monde.Meta.Corps); // pas encore de repère : rien ne part, rien n'est inventé

            var ok = Assert.IsType<OkObjectResult>(await monde.Repere(parent.Id));
            Assert.Contains($"essai-{parent.Id}", System.Text.Json.JsonSerializer.Serialize(ok.Value));
            UnSeulStartTrial(monde, parent.Id);
        }

        [Fact]
        public async Task Un_second_repere_ou_signal_ne_renvoie_rien_un_seul_envoi_par_parent()
        {
            var monde = new Monde();
            var parent = await monde.Fiche(monde.Abonnements()).GetOrCreateAsync("course-3", null, null, null);
            await monde.Repere(parent.Id);

            await monde.Repere(parent.Id);
            await new SignalEssaiOuvert(monde.Conversions()).EssaiOuvertAsync(parent.Id);

            UnSeulStartTrial(monde, parent.Id);
        }

        [Fact]
        public async Task Fiche_deja_existante_aucun_signal()
        {
            var monde = new Monde();
            var signal = new Mock<ISignalEssaiOuvert>();
            var premier = await monde.Fiche(monde.Abonnements(), signal.Object).GetOrCreateAsync("course-4", null, null, null);
            var second = await monde.Fiche(monde.Abonnements(), signal.Object).GetOrCreateAsync("course-4", null, null, null);

            Assert.Equal(premier.Id, second.Id);
            signal.Verify(s => s.EssaiOuvertAsync(premier.Id, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task Essai_refuse_aucun_signal()
        {
            var monde = new Monde();
            var signal = new Mock<ISignalEssaiOuvert>();
            var abonnements = new Mock<IAbonnementRepository>();
            abonnements.Setup(a => a.OuvrirEssaiAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync((EtatQuota?)null);

            await monde.Fiche(abonnements, signal.Object).GetOrCreateAsync("course-5", null, null, null);

            signal.Verify(s => s.EssaiOuvertAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task Un_signal_qui_echoue_meme_par_delai_depasse_ne_bloque_jamais_la_connexion()
        {
            foreach (var erreur in new Exception[] { new TaskCanceledException("délai Graph"), new InvalidOperationException("base") })
            {
                var monde = new Monde();
                var signal = new Mock<ISignalEssaiOuvert>();
                signal.Setup(s => s.EssaiOuvertAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ThrowsAsync(erreur);

                var parent = await monde.Fiche(monde.Abonnements(), signal.Object).GetOrCreateAsync("course-6", null, null, null);

                Assert.True(parent.Id > 0);
                Assert.True(monde.Essai!.EstEssai);
            }
        }
    }
}
