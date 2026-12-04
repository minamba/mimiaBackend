using System.Net;
using Anthropic;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;
using DomainMessage = SchoolWebApp.Domain.Models.Message;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// CORRIGER d'Ismail (04/12) sur « je suis prêt » (bdf65b3) :
    /// 1. la vraie réponse à la question 1 peut être un mot de mise en route (« go », « vamos », « listo », « vas-y »,
    ///    « on y va », « commencer »…) : en cours de langue ou sur une question de langue, seules les formes explicites
    ///    restent au code ; et le code n'intervient qu'UNE fois par évaluation ;
    /// 2. passage par RepondreAsync : 1 seul fragment, 0 jeton, et un client modèle qui échoue s'il est appelé.
    /// </summary>
    public class EvaluationMiseEnRouteCorrigerTests
    {
        private static (string?, string?) P(string c) => ("assistant", c);
        private static (string?, string?) E(string c) => ("user", c);
        private static string Tour(string dit) => dit + "\n\n" + PromptsPedagogiques.MarqueurEvaluationEnCours();

        private static (string?, string?)[] Fil(string q1) =>
        [
            P("Tu veux qu'on fasse une évaluation notée ? [SUPPORT_EVALUATION]"),
            E("[ÉVALUATION À L'ORDINATEUR — l'élève a cliqué sur « L'ordinateur ».]"),
            P(q1),
        ];

        // Sondes d'Ismail (revues/eval-je-suis-pret/ismail-v1/sondes.py) : la vraie réponse va au MODÈLE.
        [Theory]
        [InlineData("Question 1 : complète avec le bon verbe : « I ___ to school every day. » Dis-moi quand tu es prêt, ou réponds directement. [DEBUT_EVALUATION]", "go")]
        [InlineData("Question 1 : conjugue le verbe ir au présent, à la 1re personne du pluriel (nosotros). Dis-moi quand tu es prêt. [DEBUT_EVALUATION]", "vamos")]
        [InlineData("Question 1 : comment dit-on « intelligent » en espagnol (adjectif, masculin) ? [DEBUT_EVALUATION]", "listo")]
        [InlineData("Question 1 : écris l'impératif du verbe aller, 2e personne du singulier, suivi du pronom y. [DEBUT_EVALUATION]", "vas-y")]
        [InlineData("Question 1 : écris l'impératif du verbe aller, 2e personne du pluriel, suivi du pronom y. [DEBUT_EVALUATION]", "Allez-y")]
        [InlineData("Question 1 : donne l'infinitif du verbe conjugué dans « nous commençons ». [DEBUT_EVALUATION]", "commencer")]
        [InlineData("Question 1 : quel verbe du 1er groupe signifie « jeter avec force » ? [DEBUT_EVALUATION]", "lancer")]
        [InlineData("Question 1 : what is the base form of 'went'? [DEBUT_EVALUATION]", "go")]
        [InlineData("Question 1 : comment dit-on « nous allons » en espagnol ? [DEBUT_EVALUATION]", "vamos")]
        [InlineData("Question 1 : quel est le contraire de « stop » en anglais ? [DEBUT_EVALUATION]", "go")]
        [InlineData("Question 1 : traduis « agree » en français (locution). [DEBUT_EVALUATION]", "d'accord")]
        [InlineData("Question 1 : complète : « Let's ___ to the cinema! » [DEBUT_EVALUATION]", "go")]
        [InlineData("Question 1 : complète : « On ___ au cinéma ce soir ? » (aller, présent, avec y) [DEBUT_EVALUATION]", "on y va")]
        [InlineData("Question 1 : ¿Cómo se dice « intelligente » en español? [DEBUT_EVALUATION]", "listo")]
        [InlineData("Question 1 : Comment dit-on « prête » au féminin en espagnol ? [DEBUT_EVALUATION]", "lista")]
        [InlineData("Question 1 : traduis « listo » en français. [DEBUT_EVALUATION]", "prêt")]
        public void Sondes_ismail_question_de_langue_le_mot_seul_va_au_modele(string q1, string dit)
        {
            Assert.Null(MiseEnRouteEvaluation.Reponse(Fil(q1), Tour(dit)));
            Assert.Null(MiseEnRouteEvaluation.Reponse(Fil(q1), Tour(dit), "FRANCAIS"));
        }

        // Une forme explicite reste au code, même sur une question de langue (« je suis prêt » ne répond pas à « I ___ »).
        [Theory]
        [InlineData("Je suis prêt.")]
        [InlineData("je suis prête")]
        [InlineData("I'm ready")]
        [InlineData("estoy listo")]
        [InlineData("estoy lista")]
        [InlineData("C'est parti !")]
        [InlineData("On commence")]
        [InlineData("oui je suis prêt")]
        public void Question_de_langue_forme_explicite_le_code_repond(string dit)
        {
            var fil = Fil("Question 1 : complète avec le bon verbe : « I ___ to school every day. » Dis-moi quand tu es prêt. [DEBUT_EVALUATION]");
            Assert.True(MiseEnRouteEvaluation.EstMiseEnRouteExplicite(dit), dit);
            Assert.NotNull(MiseEnRouteEvaluation.Reponse(fil, Tour(dit)));
            Assert.NotNull(MiseEnRouteEvaluation.Reponse(fil, Tour(dit), "ANGLAIS"));
        }

        // En cours de langue, même une question 1 neutre : un mot seul va au modèle (espagnol prioritaire).
        [Theory]
        [InlineData("ESPAGNOL", "vamos")]
        [InlineData("ESPAGNOL", "listo")]
        [InlineData("ESPAGNOL", "sí, listo")]
        [InlineData("ESPAGNOL", "ok")]
        [InlineData("ANGLAIS", "go")]
        [InlineData("ANGLAIS", "let's go")]
        [InlineData("FRANCAIS", "vas-y")]
        [InlineData("FRANCAIS", "on y va")]
        [InlineData("anglais", "ok")]
        public void Cours_de_langue_mot_seul_va_au_modele(string matiere, string dit)
        {
            var fil = Fil("Question 1 : réponds à la question de Pedro sur sa journée. [DEBUT_EVALUATION]");
            Assert.Null(MiseEnRouteEvaluation.Reponse(fil, Tour(dit), matiere));
            Assert.NotNull(MiseEnRouteEvaluation.Reponse(fil, Tour("estoy listo"), matiere));
            // Contre-cas qui isole la matière : la même question hors cours de langue, le mot seul reste au code.
            Assert.NotNull(MiseEnRouteEvaluation.Reponse(fil, Tour(dit), "MATHS"));
        }

        [Theory]
        [InlineData("Je suis prêt.")]
        [InlineData("ok")]
        [InlineData("Prêt, 84")]
        [InlineData("ok 84")]
        [InlineData("si")]
        [InlineData("je suis prêt Yann")]
        public void Sondes_ismail_calcul_inchange(string dit)
        {
            var fil = Fil("Question 1 : calcule 12 × 7. [DEBUT_EVALUATION]");
            var attendu = dit is "Je suis prêt." or "ok";
            Assert.Equal(attendu, MiseEnRouteEvaluation.Reponse(fil, Tour(dit)) is not null);
        }

        [Fact]
        public void Le_code_n_intervient_qu_une_fois_par_evaluation()
        {
            var fil = Fil("Question 1 : traduis « Me gusta el cine ». Dis-moi quand tu es prêt. [DEBUT_EVALUATION]");
            var code = MiseEnRouteEvaluation.Reponse(fil, Tour("estoy listo"), "ESPAGNOL");
            Assert.NotNull(code);
            (string?, string?)[] apres = [.. fil, E(Tour("estoy listo")), P(code!)];
            // 2e mise en route, même explicite : le modèle (pas de « j'attends ta réponse » en boucle).
            Assert.Null(MiseEnRouteEvaluation.Reponse(apres, Tour("estoy listo"), "ESPAGNOL"));
            Assert.Null(MiseEnRouteEvaluation.Reponse(apres, Tour("Je suis prêt.")));
            Assert.Null(MiseEnRouteEvaluation.Reponse(apres, Tour("vamos"), "ESPAGNOL"));
        }

        // ---------- Point 2 : passage par RepondreAsync ----------

        private sealed class ModeleInterdit : HttpMessageHandler
        {
            public int Appels;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Interlocked.Increment(ref Appels);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
                { Content = new StringContent("{\"type\":\"error\",\"error\":{\"type\":\"api_error\",\"message\":\"modele interdit\"}}") });
            }
        }

        /// <summary>Dépôts factices : collections vides (List, Dictionary, tableaux…), Task de ces valeurs, sinon défaut.</summary>
        private sealed class Vide : DefaultValueProvider
        {
            protected override object? GetDefaultValue(Type type, Mock mock) => Valeur(type);

            private static object? Valeur(Type t)
            {
                if (t == typeof(Task)) return Task.CompletedTask;
                if (t.IsGenericType && t.GetGenericTypeDefinition() == typeof(Task<>))
                {
                    var r = Valeur(t.GetGenericArguments()[0]);
                    return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(t.GetGenericArguments()[0]).Invoke(null, [r]);
                }
                if (t == typeof(string)) return null;
                if (t.IsArray) return Array.CreateInstance(t.GetElementType()!, 0);
                if (t.IsValueType) return Activator.CreateInstance(t);
                if (t.IsGenericType && t.IsInterface)
                {
                    var a = t.GetGenericArguments();
                    var d = t.GetGenericTypeDefinition();
                    if (a.Length == 1 && (d == typeof(IEnumerable<>) || d == typeof(IReadOnlyList<>) || d == typeof(IReadOnlyCollection<>)
                        || d == typeof(IList<>) || d == typeof(ICollection<>)))
                        return Activator.CreateInstance(typeof(List<>).MakeGenericType(a));
                    if (a.Length == 2 && (d == typeof(IReadOnlyDictionary<,>) || d == typeof(IDictionary<,>)))
                        return Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(a));
                }
                if (!t.IsAbstract && !t.IsInterface && t.Namespace?.StartsWith("System.Collections") == true
                    && t.GetConstructor(Type.EmptyTypes) is not null)
                    return Activator.CreateInstance(t);
                return null;
            }
        }

        private static T M<T>() where T : class => new Mock<T> { DefaultValueProvider = new Vide() }.Object;

        private static (AgentPedagogiqueService, ModeleInterdit) Agent()
        {
            var handler = new ModeleInterdit();
            var client = new AnthropicClient { ApiKey = "test-sans-cle", HttpClient = new HttpClient(handler), MaxRetries = 0 };
            var options = Options.Create(new OptionsClaude());
            var service = new AgentPedagogiqueService(
                client,
                M<IMaitriseService>(),
                M<IFicheRepository>(),
                M<IBibliothequePlanchesService>(),
                M<IPlancheRepository>(),
                M<IReglageRepository>(),
                M<SchoolWebApp.Api.Services.Jeux.IJeuxService>(),
                new MemoryCache(new MemoryCacheOptions()),
                options,
                NullLogger<AgentPedagogiqueService>.Instance,
                M<IControleScolaireRepository>(),
                new SchoolWebApp.Api.Services.PiecesJointes.TranscripteurDocuments(client, options, M<IJournalClaudeRepository>()),
                M<IOrientationRepository>(),
                M<IAdminRepository>(),
                M<IEvaluationRepository>(),
                M<IStockageCoursControles>(),
                M<IMotsVerifiesRepository>());
            return (service, handler);
        }

        private static List<DomainMessage> Historique() =>
        [
            new DomainMessage { Role = "assistant", Contenu = "Tu veux qu'on fasse une évaluation notée ? [SUPPORT_EVALUATION]" },
            new DomainMessage { Role = "user", Contenu = "[ÉVALUATION À L'ORDINATEUR — l'élève a cliqué sur « L'ordinateur ».]" },
            new DomainMessage { Role = "assistant", Contenu = "Question 1 : calcule 12 × 7. Dis-moi quand tu es prêt. [DEBUT_EVALUATION]" },
        ];

        [Fact]
        public async Task RepondreAsync_mise_en_route_un_fragment_zero_jeton_sans_appel_au_modele()
        {
            var (agent, modele) = Agent();
            var bilan = new TaskCompletionSource<BilanTour>();
            var fragments = new List<string>();
            await foreach (var f in agent.RepondreAsync(new Eleve(), new Conversation { MatiereCode = "MATHS" }, Historique(),
                               Tour("Je suis prêt."), bilan))
                fragments.Add(f.Texte);

            Assert.Equal(0, modele.Appels);
            var unique = Assert.Single(fragments);
            Assert.StartsWith(MiseEnRouteEvaluation.Ouverture, unique);
            Assert.Contains("calcule 12 × 7", unique);
            Assert.True(bilan.Task.IsCompleted);
            var b = await bilan.Task;
            Assert.Equal(unique, b.TexteComplet);
            Assert.Equal(0, b.TokensEntree + b.TokensSortie + b.TokensCacheLecture + b.TokensCacheEcriture);
        }

        [Fact]
        public async Task RepondreAsync_hors_accueil_aucun_le_modele_est_appele()
        {
            var (agent, modele) = Agent();
            var bilan = new TaskCompletionSource<BilanTour>();
            Exception? erreur = null;
            try
            {
                await foreach (var _ in agent.RepondreAsync(new Eleve(), new Conversation { MatiereCode = "MATHS" }, Historique(),
                                   Tour("Je suis prêt."), bilan, accueil: TypeAccueil.PremiereSeance)) { }
            }
            catch (Exception e) { erreur = e; /* le faux modèle répond 500 : seul compte le fait qu'il ait été appelé */ }
            Assert.True(modele.Appels >= 1, "le modèle aurait dû être appelé hors TypeAccueil.Aucun ; " + erreur);
        }

        [Fact]
        public async Task RepondreAsync_cours_d_espagnol_vamos_seul_va_au_modele()
        {
            // La matière de la conversation est bien transmise : « vamos » seul peut être la réponse en espagnol.
            var (agent, modele) = Agent();
            var bilan = new TaskCompletionSource<BilanTour>();
            Exception? erreur = null;
            try
            {
                await foreach (var _ in agent.RepondreAsync(new Eleve(), new Conversation { MatiereCode = "ESPAGNOL" }, Historique(),
                                   Tour("vamos"), bilan)) { }
            }
            catch (Exception e) { erreur = e; }
            Assert.True(modele.Appels >= 1, "en cours d'espagnol, « vamos » seul doit aller au modèle ; " + erreur);
        }
    }
}
