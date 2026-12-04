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
    /// Signalement #132 : le fait « QUESTIONS DE CE CONTRÔLE » part bien au modèle avec le tour de l'élève
    /// (branchement dans AgentPedagogiqueService.RepondreAsync). Faux modèle qui garde le corps de la requête et répond 500.
    /// </summary>
    public class Signalement132CompteDesQuestionsAgentTests
    {
        private sealed class ModeleEspion : HttpMessageHandler
        {
            public readonly List<string> Corps = [];
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                Corps.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct));
                return new HttpResponseMessage(HttpStatusCode.InternalServerError)
                { Content = new StringContent("{\"type\":\"error\",\"error\":{\"type\":\"api_error\",\"message\":\"espion\"}}") };
            }
        }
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

        private static (AgentPedagogiqueService, ModeleEspion) Agent()
        {
            var handler = new ModeleEspion();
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

        private static async Task<string> CorpsEnvoye(List<DomainMessage> historique, string message, TypeAccueil accueil = TypeAccueil.Aucun)
        {
            var (agent, modele) = Agent();
            try
            {
                await foreach (var _ in agent.RepondreAsync(new Eleve(), new Conversation { MatiereCode = "PHYSIQUE_CHIMIE" },
                                   historique, message, new TaskCompletionSource<BilanTour>(), accueil: accueil)) { }
            }
            catch (Exception) { /* le faux modèle répond 500 : seul compte ce qui lui a été envoyé */ }
            Assert.NotEmpty(modele.Corps);
            return System.Text.RegularExpressions.Regex.Unescape(modele.Corps[0]);
        }

        private static List<DomainMessage> Fil57() =>
        [
            new() { Role = "user", Contenu = "Je préfère faire une évaluation notée sur la cinétique maintenant, s'il te plaît." },
            new() { Role = "assistant", Contenu = "Parfait, c'est une évaluation de quatre questions sur la cinétique chimique.\n\nQuestion 1. On a [A]0 = 0,80 mol/L et k = 0,030 s⁻¹ pour une réaction d'ordre 1. Calcule [A] à t = 20 s.\n\nRéponds quand tu es prêt.\n\n[DEBUT_EVALUATION]" },
            new() { Role = "user", Contenu = "Je suis prêt" },
            new() { Role = "assistant", Contenu = "D'accord, c'est parti ! Voici la question 1, j'attends ta réponse :\n\nQuestion 1. On a [A]0 = 0,80 mol/L et k = 0,030 s⁻¹ pour une réaction d'ordre 1. Calcule [A] à t = 20 s." },
            new() { Role = "user", Contenu = "[A] = 0,80 × exp(-0,030 × 20) = 0,80 × exp(-0,6) ≈ 0,44 mol/L" },
            new() { Role = "assistant", Contenu = "D'accord, c'est noté.\n\nQuestion 2. On a [A]0 = 0,25 mol/L et t1/2 = 15 s pour une réaction d'ordre 1. Calcule la constante de vitesse k." },
            new() { Role = "user", Contenu = "k = ln2 / t1/2 = 0,693 / 15 ≈ 0,046 s⁻¹" },
            new() { Role = "assistant", Contenu = "D'accord, c'est noté.\n\nQuestion 3. On a une réaction d'ordre 1 avec k = 0,025 s⁻¹. Calcule la vitesse volumique de disparition du réactif A quand [A] = 0,60 mol/L." },
        ];

        [Fact]
        public async Task Fil57_le_fait_part_au_modele_avec_la_reponse_a_la_question_3()
        {
            var corps = await CorpsEnvoye(Fil57(), "v = k × [A] = 0,025 × 0,60 = 0,015 mol·L⁻¹·s⁻¹\n\n" + PromptsPedagogiques.MarqueurEvaluationEnCours());
            Assert.Contains("QUESTIONS DE CE CONTRÔLE", corps);
            Assert.Contains("la prochaine est la question 4", corps);
        }

        // CORRIGER Ismail (point 1) : sur une relance du minuteur (« il faut clôturer », « il est parti, conclus »),
        // « Pas de note avant sa réponse à la question 4 » contredirait l'ordre de noter → aucun fait ; en tour normal, le fait part.
        [Theory]
        [InlineData(TypeAccueil.ClotureForcee, false)]
        [InlineData(TypeAccueil.DepartAnticipe, false)]
        [InlineData(TypeAccueil.Aucun, true)]
        public async Task Fil57_le_fait_ne_part_que_sur_un_vrai_tour_de_l_eleve(TypeAccueil accueil, bool attendu)
        {
            var corps = await CorpsEnvoye(Fil57(), "v = k × [A] = 0,025 × 0,60 = 0,015 mol·L⁻¹·s⁻¹\n\n" + PromptsPedagogiques.MarqueurEvaluationEnCours(), accueil);
            Assert.Equal(attendu, corps.Contains("QUESTIONS DE CE CONTRÔLE"));
        }

        [Fact]
        public async Task Hors_controle_aucun_fait()
        {
            var corps = await CorpsEnvoye([new() { Role = "assistant", Contenu = "Bonjour, on travaille la cinétique ?" }], "Oui");
            Assert.DoesNotContain("QUESTIONS DE CE CONTRÔLE", corps);
        }
    }
}
