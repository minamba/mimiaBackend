using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SchoolWebApp.Api.Services.Publicite;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LES CONVERSIONS META (Camara, 01/12/2026, « l'identifiant seul ») : ce qui part chez Meta, et quand rien ne part.
    /// </summary>
    public class ConversionsMetaTests
    {
        private const string Fbp = "fb.1.1796092107402.932240978936900168";
        private const string Fbc = "fb.1.1796092107402.IwAR2abc-DEF_123";
        private const string Navigateur = "Mozilla/5.0 (Windows NT 10.0) Chrome/131.0";

        private static RepereMeta Repere(string? fbc = Fbc, DateTime? essai = null) =>
            new(7, Fbp, fbc, Navigateur, DateTime.UtcNow, essai);

        // ------------------------------------------------------------------ validation

        [Theory]
        [InlineData(Fbp, true)]
        [InlineData("fb.1.1796092107402.1", true)]
        [InlineData(null, false)]
        [InlineData("", false)]
        [InlineData("GA1.2.123.456", false)]
        [InlineData("fb.1.abc.123", false)]
        public void Fbp_bien_forme_seulement(string? fbp, bool attendu) => Assert.Equal(attendu, ConversionsMeta.FbpValide(fbp));

        [Theory]
        [InlineData(null, true)]
        [InlineData(Fbc, true)]
        [InlineData("fb.1.1796092107402.<script>", false)]
        public void Fbc_bien_forme_ou_absent(string? fbc, bool attendu) => Assert.Equal(attendu, ConversionsMeta.FbcValide(fbc));

        [Fact]
        public void Le_navigateur_est_borne_et_nettoye()
        {
            Assert.Null(ConversionsMeta.Navigateur("   "));
            Assert.Equal("Chrome", ConversionsMeta.Navigateur("Chr\nome"));
            Assert.Equal(ConversionsMeta.LongueurMaxNavigateur, ConversionsMeta.Navigateur(new string('a', 900))!.Length);
        }

        // ------------------------------------------------------------------ ce qui part

        [Fact]
        public void L_abonnement_porte_l_identifiant_le_montant_et_rien_de_personnel()
        {
            var e = ConversionsMeta.Evenement(ConversionsMeta.Abonnement, "cs_test_1", Repere(), new DateTime(2026, 12, 1, 10, 0, 0, DateTimeKind.Utc), 19.9m, "eur", "Solo");
            var json = JsonSerializer.Serialize(e);

            Assert.Equal("Subscribe", e["event_name"]);
            Assert.Equal("cs_test_1", e["event_id"]);
            Assert.Equal("website", e["action_source"]);
            Assert.Contains("\"fbp\":\"" + Fbp + "\"", json);
            Assert.Contains("\"fbc\":\"" + Fbc + "\"", json);
            Assert.Contains("\"client_user_agent\"", json);
            Assert.Contains("\"currency\":\"EUR\"", json);
            Assert.Contains("\"value\":19.9", json);
            foreach (var interdit in new[] { "\"em\"", "\"ph\"", "\"fn\"", "\"ln\"", "client_ip_address", "external_id" })
            {
                Assert.DoesNotContain(interdit, json);
            }
        }

        [Fact]
        public void L_essai_n_a_ni_montant_ni_fbc_quand_il_n_y_en_a_pas()
        {
            var e = ConversionsMeta.Evenement(ConversionsMeta.Essai, "essai-7", Repere(fbc: null), DateTime.UtcNow);
            var json = JsonSerializer.Serialize(e);

            Assert.Equal("StartTrial", e["event_name"]);
            Assert.False(e.ContainsKey("custom_data"));
            Assert.DoesNotContain("\"fbc\"", json);
        }

        // ------------------------------------------------------------------ quand rien ne part

        private sealed class FauxReperes(RepereMeta? repere) : IRepereMetaRepository
        {
            public RepereMeta? Repere { get; private set; } = repere;
            public bool EssaiMarque { get; private set; }
            public bool Supprime { get; private set; }

            public Task EnregistrerAsync(int parentId, string fbp, string? fbc, string navigateur, CancellationToken ct = default) => Task.CompletedTask;
            public Task<RepereMeta?> GetAsync(int parentId, CancellationToken ct = default) => Task.FromResult(Repere);
            public Task MarquerEssaiEnvoyeAsync(int parentId, CancellationToken ct = default) { EssaiMarque = true; return Task.CompletedTask; }
            public Task SupprimerAsync(int parentId, CancellationToken ct = default) { Supprime = true; return Task.CompletedTask; }
            public Task<int> PurgerAsync(DateTime releveAvantUtc, CancellationToken ct = default) => Task.FromResult(0);
        }

        private sealed class FauxReglages(bool actif) : IReglageRepository
        {
            public Task<bool> EstActifAsync(string cle, bool parDefaut = false, CancellationToken ct = default) => Task.FromResult(actif);
            public Task DefinirAsync(string cle, bool actif, CancellationToken ct = default) => Task.CompletedTask;
            public Task<string?> LireAsync(string cle, CancellationToken ct = default) => Task.FromResult<string?>(null);
            public Task EcrireAsync(string cle, string valeur, CancellationToken ct = default) => Task.CompletedTask;
            public Task<IReadOnlyDictionary<string, string>> GetTousAsync(CancellationToken ct = default) =>
                Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>());
        }

        private sealed class FauxMeta : HttpMessageHandler
        {
            public int Appels { get; private set; }
            public string? Corps { get; private set; }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage requete, CancellationToken ct)
            {
                Appels++;
                Corps = await requete.Content!.ReadAsStringAsync(ct);
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"events_received\":1}") };
            }
        }

        private static (ConversionsMetaService Service, FauxMeta Meta, FauxReperes Reperes) Monter(
            RepereMeta? repere, bool interrupteur = true, string? jeton = "jeton-de-test")
        {
            var meta = new FauxMeta();
            var reperes = new FauxReperes(repere);
            var service = new ConversionsMetaService(
                new HttpClient(meta), reperes, new FauxReglages(interrupteur),
                Options.Create(new OptionsMeta { JetonConversions = jeton }),
                NullLogger<ConversionsMetaService>.Instance);
            return (service, meta, reperes);
        }

        [Fact]
        public async Task Rien_ne_part_sans_repere_c_est_a_dire_sans_accord_a_la_publicite()
        {
            var (service, meta, _) = Monter(repere: null);
            await service.EssaiOuvertAsync(7);
            await service.AbonnementOuvertAsync(7, "cs_1", 19.9m, "eur", "Solo");
            Assert.Equal(0, meta.Appels);
        }

        [Fact]
        public async Task Rien_ne_part_interrupteur_eteint_ou_sans_jeton()
        {
            var (eteint, meta1, _) = Monter(Repere(), interrupteur: false);
            await eteint.EssaiOuvertAsync(7);
            var (sansJeton, meta2, _) = Monter(Repere(), jeton: null);
            await sansJeton.EssaiOuvertAsync(7);

            Assert.Equal(0, meta1.Appels);
            Assert.Equal(0, meta2.Appels);
        }

        [Fact]
        public async Task L_essai_part_une_fois_et_l_abonnement_efface_le_repere()
        {
            var (service, meta, reperes) = Monter(Repere());
            await service.EssaiOuvertAsync(7);
            Assert.Equal(1, meta.Appels);
            Assert.Contains("StartTrial", meta.Corps);
            Assert.True(reperes.EssaiMarque);

            var (deja, meta2, _) = Monter(Repere(essai: DateTime.UtcNow));
            await deja.EssaiOuvertAsync(7);
            Assert.Equal(0, meta2.Appels);

            await service.AbonnementOuvertAsync(7, "cs_1", 19.9m, "eur", "Solo");
            Assert.Contains("Subscribe", meta.Corps);
            Assert.True(reperes.Supprime);
        }

        [Fact]
        public async Task Le_serveur_envoie_reellement_event_name_StartTrial_identique_au_navigateur()
        {
            // Retour d'Ismail (04/12/2026) : Meta ne dédoublonne que si event_name ET event_id sont identiques des deux
            // côtés. Le navigateur envoie fbq('track', 'StartTrial', {}, { eventID: 'essai-<parent>' }) (metaPixel.js,
            // signalerEssai) : on lit ici le corps RÉELLEMENT posté à Meta, et on compare à la chaîne écrite en dur
            // (pas à la constante : la changer seule doit faire échouer ce test).
            var (service, meta, _) = Monter(Repere());
            await service.EssaiOuvertAsync(7);

            Assert.Equal(1, meta.Appels);
            using var doc = System.Text.Json.JsonDocument.Parse(meta.Corps!);
            var donnees = doc.RootElement.GetProperty("data");
            Assert.Equal(1, donnees.GetArrayLength());
            var evenement = donnees[0];
            Assert.Equal("StartTrial", evenement.GetProperty("event_name").GetString());
            Assert.Equal("essai-7", evenement.GetProperty("event_id").GetString());
            Assert.Equal("essai-7", ConversionsMeta.IdentifiantEssai(7)); // celui rendu au navigateur (evenementEssai)
            Assert.Equal("website", evenement.GetProperty("action_source").GetString());
        }

        [Fact]
        public async Task Le_StartTrial_porte_toujours_l_identifiant_essai_parent_quel_que_soit_le_chemin()
        {
            // Contrôle d'Ismail (04/12/2026) : /abonnements/essai et le repère passent par le MÊME EssaiOuvertAsync, donc le
            // même event_id « essai-<parent> » : si les deux partent avant l'écriture d'EssaiEnvoyeLe, Meta dédoublonne.
            var (s1, meta1, _) = Monter(Repere());
            var (s2, meta2, _) = Monter(Repere());
            await Task.WhenAll(s1.EssaiOuvertAsync(7), s2.EssaiOuvertAsync(7));

            foreach (var corps in new[] { meta1.Corps!, meta2.Corps! })
            {
                Assert.Contains("\"event_id\":\"essai-7\"", corps);
                foreach (var interdit in new[] { "\"em\"", "\"ph\"", "\"fn\"", "\"ln\"", "client_ip_address", "external_id", "@" })
                    Assert.DoesNotContain(interdit, corps);
            }
        }
    }
}
