using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Voix;

namespace SchoolWebApp.Tests.CorpusRejeu
{
    /// <summary>
    /// BANC DE REJEU DU CORPUS (règle anti allers-retours de Min's, 30/11/2026). Ne teste rien : il PHOTOGRAPHIE.
    /// Chaque détecteur pur est passé sur les 574 messages prof et 406 messages élève réels (revues/corpus du cerveau),
    /// et chaque résultat est écrit dans un INSTANTANÉ trié (un fichier par détecteur : « message ⇒ résultat »).
    /// Deux instantanés (avant / après une modification) se comparent avec outils/corpus-rejeu.sh, qui produit
    /// corpus-diff.txt. Aucun appel au modèle, aucune base : 0 $.
    /// - Corpus lu : $CORPUS_REJEU_DOSSIER (le script y met revues/corpus du cerveau), sinon la copie CorpusRejeu/corpus.
    /// Facultatif : messages-prof-brut.json (messages prof AVEC balises, « fil-brut ») est ajouté aux messages prof s'il existe.
    /// - Instantané écrit dans : $CORPUS_REJEU_SORTIE, sinon &lt;dossier de sortie des tests&gt;/corpus-instantane.
    /// - Lancer seul : dotnet test tests/SchoolWebApp.Tests --filter Categorie=CorpusRejeu
    /// Ajouter un détecteur : une ligne Ecrire("Nom", messages, m =&gt; …) ; le résultat doit être court et stable.
    /// </summary>
    [Trait("Categorie", "CorpusRejeu")]
    public class CorpusRejeuTests
    {
        private sealed record Message(string Source, string Texte, bool? Micro);

        private static readonly string Dossier = Environment.GetEnvironmentVariable("CORPUS_REJEU_DOSSIER") is { Length: > 0 } d
            ? d : Path.Combine(AppContext.BaseDirectory, "CorpusRejeu", "corpus");

        private static readonly string Sortie = Environment.GetEnvironmentVariable("CORPUS_REJEU_SORTIE") is { Length: > 0 } s
            ? s : Path.Combine(AppContext.BaseDirectory, "corpus-instantane");

        private static readonly Lazy<IReadOnlyList<Message>> Profs = new(() => Lire("messages-prof.json").Concat(Lire("messages-prof-brut.json", facultatif: true)).ToList());
        private static readonly Lazy<IReadOnlyList<Message>> Eleves = new(() => Lire("messages-eleve.json"));

        /// <summary>Question fixe à laquelle l'élève « répond » pour les détecteurs à deux messages.</summary>
        private const string Question = "Combien font 3 fois 4 ?";
        private const string QuestionEspagnol = "¿Cómo te llamas? Réponds en espagnol.";

        private static IReadOnlyList<Message> Lire(string fichier, bool facultatif = false)
        {
            var chemin = Path.Combine(Dossier, fichier);
            if (facultatif && !File.Exists(chemin)) return Array.Empty<Message>();
            Assert.True(File.Exists(chemin), $"Corpus introuvable : {chemin}");
            using var doc = JsonDocument.Parse(File.ReadAllText(chemin));
            return doc.RootElement.EnumerateArray()
                .Select(e => new Message(
                    e.TryGetProperty("source", out var so) ? so.GetString() ?? "" : "",
                    e.TryGetProperty("texte", out var t) ? t.GetString() ?? "" : "",
                    e.TryGetProperty("micro", out var mi) && mi.ValueKind is JsonValueKind.True or JsonValueKind.False ? mi.GetBoolean() : null))
                .Where(m => m.Texte.Length > 0)
                .ToList();
        }

        /// <summary>Une ligne par message, triée (ordinal) : « message ⇒ résultat ». Retours à la ligne visibles (⏎).</summary>
        private static void Ecrire(string detecteur, IEnumerable<Message> messages, Func<Message, object?> resultat)
        {
            Directory.CreateDirectory(Sortie);
            var lignes = new List<string>();
            foreach (var m in messages)
            {
                string r;
                try { r = Rendre(resultat(m)); }
                catch (Exception e) { r = "EXCEPTION " + e.GetType().Name; }
                lignes.Add(Plat(m.Texte) + " ⇒ " + r);
            }
            lignes = lignes.Distinct().OrderBy(l => l, StringComparer.Ordinal).ToList();
            File.WriteAllLines(Path.Combine(Sortie, detecteur + ".txt"), lignes, new UTF8Encoding(false));
        }

        private static string Rendre(object? r) => r switch
        {
            null => "∅",
            bool b => b ? "OUI" : "non",
            string s => Plat(s),
            System.Collections.IEnumerable e => "[" + string.Join(" | ", e.Cast<object?>().Select(Rendre)) + "]",
            _ => Plat(r.ToString() ?? "∅"),
        };

        private static string Plat(string s) => s.Replace("\r", "").Replace("\n", "⏎").Replace("\t", " ");

        /// <summary>Un texte réécrit : « = » s'il est inchangé (instantané lisible), sinon le texte réécrit.</summary>
        private static string Reecrit(string avant, string apres) => apres == avant ? "=" : Plat(apres);

        private static Regex RegexPrivee(Type type, string nom) =>
            (Regex)type.GetMethod(nom, BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!;

        // ------------------------------------------------------------------ FormeJusteGarde (pire cas sur le corpus prof)

        /// <summary>
        /// Audit espagnol 2 (D12/D10) : chaque message prof du corpus passé dans la garde, avec des mots courants en attente
        /// (accueil) ou un ✗ de pronom réfléchi au tableau. « = » si rien ne change. Pour(fil, reponse[, accueil]) par réflexion
        /// (le paramètre accueil n'existe pas avant D12).
        /// </summary>
        [Fact]
        public void FormeJusteGarde_instantane()
        {
            var pour = typeof(FormeJusteGarde).GetMethod("Pour", BindingFlags.NonPublic | BindingFlags.Static)!;
            object? Garde(List<(string Role, string? Contenu)> fil, string? reponse, bool accueil) =>
                pour.Invoke(null, pour.GetParameters().Length == 3 ? [fil, reponse, accueil] : [fil, reponse]);
            string Filtre(object? g, string texte)
            {
                if (g is not FormeJusteGarde garde) return "pas de garde";
                return Reecrit(texte, garde.Passer(texte) + garde.Terminer());
            }
            var accueil = new List<(string Role, string? Contenu)>
            {
                ("user", "Ayer mi padre comio en casa. Mi madre esta cansada. Me yamo Adam, hablo espanol y frances."),
                ("assistant", "[ARDOISE]\nAyer mi padre comio en casa. Mi madre esta cansada. Me yamo Adam, hablo espanol y frances.\n"
                    + "✗ « comio » : il manque un accent écrit\n✗ « esta » : il manque un accent écrit\n✗ « yamo » : graphie\n"
                    + "✗ « espanol » : il manque un signe sur une lettre\n✗ « frances » : il manque un accent écrit\n[/ARDOISE]\n¿Lo corriges?"),
            };
            Ecrire("FormeJusteGarde.accueil-mots-en-attente.prof", Profs.Value, m => Filtre(Garde(accueil, null, true), m.Texte));
            // #95 KO lot 15 : les mêmes mots en attente PENDANT la séance (l'élève vient de répondre « No sé. »).
            Ecrire("FormeJusteGarde.seance-mots-en-attente.prof", Profs.Value, m => Filtre(Garde(accueil, "No sé.", false), m.Texte));
            // #95 v2 (🟡 2 d'Omar) : PIRE CAS à 33 mots en attente, dont des mots HORS MotsCourants (película, música, niño…).
            var tapes = new[] { "espanol", "frances", "ingles", "Tambien", "despues", "aqui", "manana", "anos", "dias", "sabado", "miercoles",
                "pelicula", "musica", "numero", "pagina", "nino", "yamo", "comio", "telefono", "rapido", "ultimo", "proximo", "leccion",
                "facil", "dificil", "todavia", "estan", "medico", "tio" };
            var phrasePire = "Me yamo Adam. Ayer mi padre comio. " + string.Join(" ", tapes.Except(["yamo", "comio"]))
                + ". Mi madre esta cansado. Tu estas bien. La coche es roja.";
            var croixPire = string.Join("\n", tapes.Select(t => $"✗ « {t} » : il manque un accent écrit"))
                + "\n✗ « esta » : il manque un accent écrit\n✗ « estas » : il manque un accent écrit\n✗ « cansado » : accord\n✗ « La coche » : genre";
            var pire = new List<(string Role, string? Contenu)> { ("user", phrasePire), ("assistant", $"[ARDOISE]\n{phrasePire}\n{croixPire}\n[/ARDOISE]\n¿Lo corriges?") };
            Ecrire("FormeJusteGarde.seance-pire-cas-33.prof", Profs.Value, m => Filtre(Garde(pire, "No sé.", false), m.Texte));
            foreach (var (nom, eleve, ardoise) in new[]
            {
                ("yo-se", "Yo se ducho por la mañana.", "Yo se ducho por la mañana.\n✗ « se » : ce pronom ne va pas avec « yo »"),
                ("tu-se", "Tú se levantas temprano.", "Tú se levantas temprano.\n✗ « se » : ce pronom ne va pas avec « tú »"),
            })
            {
                var fil = new List<(string Role, string? Contenu)> { ("user", eleve), ("assistant", "[ARDOISE]\n" + ardoise + "\n[/ARDOISE]\n¿Qué pronombre va?") };
                Ecrire($"FormeJusteGarde.pronom-{nom}.prof", Profs.Value, m => Filtre(Garde(fil, "Je sais pas.", false), m.Texte));
            }
        }

        // ------------------------------------------------------------------ ReponseCourte

        [Fact]
        public void ReponseCourte_instantane()
        {
            Ecrire("ReponseCourte.SeContredit.prof", Profs.Value, m => ReponseCourte.SeContredit(m.Texte));
            Ecrire("ReponseCourte.Concerne.oui-au-prof", Profs.Value, m => ReponseCourte.Concerne("oui", m.Texte));
            Ecrire("ReponseCourte.Concerne.eleve", Eleves.Value, m => ReponseCourte.Concerne(m.Texte, Question));
            Ecrire("ReponseCourte.ReponseAvantQuestion.eleve", Eleves.Value, m => ReponseCourte.ReponseAvantQuestion(m.Texte, Question));
            Ecrire("ReponseCourte.ReponseAvantQuestion.eleve-langue", Eleves.Value,
                m => ReponseCourte.ReponseAvantQuestion(m.Texte, QuestionEspagnol, coursDeLangue: true));
        }

        // ------------------------------------------------------------------ LangueEtrangereAuTour (faits / fautes)

        [Fact]
        public void LangueEtrangereAuTour_instantane()
        {
            Ecrire("LangueEtrangereAuTour.FautesEspagnol.eleve", Eleves.Value,
                m => LangueEtrangereAuTour.FautesEspagnol(m.Texte).Select(f => $"{f.Tape}→{f.Juste}"));
            Ecrire("LangueEtrangereAuTour.Fait.espagnol.eleve", Eleves.Value,
                m => LangueEtrangereAuTour.Fait("agent-espagnol", "CINQUIEME", m.Texte, QuestionEspagnol, null, m.Micro ?? false));
            // #104/#100 KO lot 10 : une correction en cours au tableau (ligne ✗).
            Ecrire("LangueEtrangereAuTour.Fait.espagnol-croix.eleve", Eleves.Value,
                m => LangueEtrangereAuTour.Fait("agent-espagnol", "CINQUIEME", m.Texte,
                    "Presque !\n\n[ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]\n\n"
                    + "Tu peux me réécrire cette phrase corrigée ?", null, m.Micro ?? false));
            // #116 v2 (Omar) : mot ✗ remplacé par un autre (MotALaPlace) sous des tableaux de 4 à 6 mots.
            foreach (var (nom, ardoise) in new[]
            {
                ("esta", "Mi madre esta cansada hoy.\n✗ « esta » : il manque un accent écrit"),
                ("frances", "Hablo un poco espanol y frances.\n✗ « frances » : il manque un accent écrit"),
                ("nino", "El nino esta en casa.\n✗ « nino » : il manque le tilde"),
                ("cansado", "Mi madre está cansado hoy.\n✗ « cansado » : accorde avec madre"),
            })
                Ecrire($"LangueEtrangereAuTour.Fait.espagnol-croix-{nom}.eleve", Eleves.Value,
                    m => LangueEtrangereAuTour.Fait("agent-espagnol", "TROISIEME", m.Texte,
                        "[ARDOISE]\n" + ardoise + "\n[/ARDOISE]\n[ES]¿Qué cambia?[/ES]", null, m.Micro ?? false));
            Ecrire("LangueEtrangereAuTour.Fait.anglais.eleve", Eleves.Value,
                m => LangueEtrangereAuTour.Fait("agent-anglais", "CINQUIEME", m.Texte, "What's your name?", null, m.Micro ?? false));
            Ecrire("LangueEtrangereAuTour.PartDeLaLangue.es.eleve", Eleves.Value,
                m => LangueEtrangereAuTour.PartDeLaLangue("es", m.Texte).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
            Ecrire("LangueEtrangereAuTour.DemandePlusDeLangue.es.eleve", Eleves.Value, m => LangueEtrangereAuTour.DemandePlusDeLangue("es", m.Texte));
            Ecrire("LangueEtrangereAuTour.RefusDeLaLangue.es.eleve", Eleves.Value, m => LangueEtrangereAuTour.RefusDeLaLangue("es", m.Texte));
            Ecrire("LangueEtrangereAuTour.PasseAAutreChose.eleve", Eleves.Value, m => LangueEtrangereAuTour.PasseAAutreChose(m.Texte));
        }

        // ------------------------------------------------------------------ PrononciationEnLangue.CibleADire

        [Fact]
        public void PrononciationEnLangue_instantane()
        {
            // Le corpus prof est le texte de la SYNTHÈSE VOCALE (sans [ES]/[EN]) : la plupart des résultats sont ∅ tant
            // que le corpus « fil-brut » (avec balises) n'est pas fourni par le coordinateur.
            Ecrire("PrononciationEnLangue.CibleADire.es.prof", Profs.Value, m => PrononciationEnLangue.CibleADire(m.Texte, "es"));
            Ecrire("PrononciationEnLangue.CibleADire.en.prof", Profs.Value, m => PrononciationEnLangue.CibleADire(m.Texte, "en"));
        }

        // ------------------------------------------------------------------ TournuresFautives / BalisesMalEcrites

        [Fact]
        public void Reecritures_instantane()
        {
            Ecrire("TournuresFautives.Corriger.prof", Profs.Value, m => Reecrit(m.Texte, TournuresFautives.Corriger(m.Texte)));
            Ecrire("BalisesMalEcrites.Corriger.prof", Profs.Value, m =>
            {
                var apres = BalisesMalEcrites.Corriger(m.Texte, out var n);
                return n == 0 && apres == m.Texte ? "=" : $"{n} : {Plat(apres)}";
            });
        }

        // ------------------------------------------------------------------ CalculAuTableau.Attente (fait « oui »)

        [Fact]
        public void CalculAuTableau_Attente_instantane()
        {
            Ecrire("CalculAuTableau.FaitApresUneAttente.oui-au-prof", Profs.Value,
                m => CalculAuTableau.FaitApresUneAttente(new[] { m.Texte }, "oui") is null ? "∅" : "FAIT");
            Ecrire("CalculAuTableau.FaitApresUneAttente.eleve-a-question", Eleves.Value,
                m => CalculAuTableau.FaitApresUneAttente(new[] { "Tu es prêt à continuer ?" }, m.Texte) is null ? "∅" : "FAIT");
        }

        // ------------------------------------------------------------------ #72 / #77 lot 10 (garanties de sortie)

        [Fact]
        public void Garanties72Et77_instantane()
        {
            // Le mot nommé quand l'élève répond « oui » à ce message du prof (le garde OuiSansReponseGarde n'agit que là).
            Ecrire("CalculAuTableau.MotDonneDuFait.oui-au-prof", Profs.Value,
                m => CalculAuTableau.MotDonneDuFait(CalculAuTableau.FaitApresUneAttente(new[] { m.Texte }, "oui"))?.Mot);
            // Pire cas : le filtre de proximité allumé sur TOUS les messages du prof (en prod : maths seulement).
            Ecrire("ProcheDe.Corriger.prof", Profs.Value, m =>
            {
                var f = new ProcheDe.Filtre("");
                return Reecrit(m.Texte, f.Passer(m.Texte) + f.Terminer());
            });
            Ecrire("ProcheDe.Fait.eleve", Eleves.Value, m => ProcheDe.Fait(m.Texte));
        }

        // ------------------------------------------------------------------ LectureDesNombres

        [Fact]
        public void LectureDesNombres_instantane()
        {
            Ecrire("LectureDesNombres.Affiche.prof", Profs.Value, m => LectureDesNombres.Affiche(m.Texte)?.Cible);
            Ecrire("LectureDesNombres.ContientUneBalise.prof", Profs.Value, m => LectureDesNombres.ContientUneBalise(m.Texte));
            Ecrire("LectureDesNombres.CanoniqueDemande.eleve", Eleves.Value, m => LectureDesNombres.CanoniqueDemande(m.Texte));
            Ecrire("LectureDesNombres.Canonique.eleve", Eleves.Value, m => LectureDesNombres.Canonique(m.Texte));
            Ecrire("LectureDesNombres.EstUneQuestion.eleve", Eleves.Value, m => LectureDesNombres.EstUneQuestion(m.Texte));
            Ecrire("LectureDesNombres.EstUneLectureHesitante.eleve", Eleves.Value, m => LectureDesNombres.EstUneLectureHesitante(m.Texte));
            Ecrire("LectureDesNombres.DemandeUneAutreActivite.eleve", Eleves.Value, m => LectureDesNombres.DemandeUneAutreActivite(m.Texte));
            Ecrire("LectureDesNombres.FaitUneRemarqueDeMethode.eleve", Eleves.Value, m => LectureDesNombres.FaitUneRemarqueDeMethode(m.Texte));
        }

        // ------------------------------------------------------------------ EcartsDictee.ParleDeCorrection (regex privée)

        [Fact]
        public void EcartsDictee_ParleDeCorrection_instantane()
        {
            var regex = RegexPrivee(typeof(EcartsDictee), "ParleDeCorrection");
            Ecrire("EcartsDictee.ParleDeCorrection.prof", Profs.Value, m => regex.IsMatch(m.Texte));
            Ecrire("EcartsDictee.ParleDeCorrection.eleve", Eleves.Value, m => regex.IsMatch(m.Texte));
        }

        // ------------------------------------------------------------------ audit espagnol 2, D7 : répétition orale

        /// <summary>
        /// D7 : DemandeDeRepetition (lu par réflexion : « absent » dans les versions qui ne l'ont pas) et le chargement de
        /// l'expression orale par DetecteurExercicesLangue, sur chaque message élève et chaque message prof seul.
        /// </summary>
        [Fact]
        public void RepetitionOrale_instantane()
        {
            var type = typeof(ReponseCourte).Assembly.GetType("SchoolWebApp.Api.Services.DemandeDeRepetition");
            var concerne = type?.GetMethod("Concerne", BindingFlags.Public | BindingFlags.Static);
            Ecrire("DemandeDeRepetition.Concerne.espagnol.eleve", Eleves.Value,
                m => concerne is null ? "absent" : concerne.Invoke(null, ["agent-espagnol", m.Texte]));
            Ecrire("DetecteurExercicesLangue.ExpressionOrale.eleve", Eleves.Value,
                m => DetecteurExercicesLangue.Concernes([], m.Texte).Contains(SchoolWebApp.Api.Services.Prompts.PromptsPedagogiques.ExerciceLangue.ExpressionOrale));
            Ecrire("DetecteurExercicesLangue.ExpressionOrale.prof", Profs.Value,
                m => DetecteurExercicesLangue.Concernes([new SchoolWebApp.Domain.Models.Message { Role = "assistant", Contenu = m.Texte }], "ok")
                    .Contains(SchoolWebApp.Api.Services.Prompts.PromptsPedagogiques.ExerciceLangue.ExpressionOrale));
        }

        // ------------------------------------------------------------------ #89 lot 11 : dictée mise de côté

        /// <summary>
        /// #89 KO lot 11 v2 (Omar) : l'élève met-il de côté la correction de dictée OUVERTE (accueil avec la dictée en
        /// attente) ? « .eleve » : son message juste après l'accueil. « .nouvelle-dictee-apres.eleve » : son message, puis une
        /// nouvelle dictée dictée, rendue et mise au tableau de comparaison — cette correction-là ne doit JAMAIS être fermée.
        /// Lu par réflexion pour comparer côte à côte : versions sans le détecteur (« absent » = jamais fermée), versions
        /// à liste de messages élève (calcul du builder d'alors), versions au fil complet (calcul du builder actuel).
        /// </summary>
        [Fact]
        public void DicteeMiseDeCote_instantane()
        {
            const string accueil = "Bonjour ! On reprend ta dictée de mots.\n[DICTEE_AU_TABLEAU]26[/DICTEE_AU_TABLEAU]\nErreur n°3, « chat » : regarde la fin du mot.";
            const string dicte = "D'accord ! [DICTEE]sac pot rue[/DICTEE] Écris les trois mots.";
            const string comparaison = "Voyons ta copie.\n[ARDOISE]\nLa dictée\nsac pot rue\nTa copie\nsac pot ru\n[/ARDOISE]\nErreur n°1, « rue » : il manque une lettre muette à la fin.";
            var methodes = typeof(NouvelleVersionDuTexte).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(x => x.Name == "DicteeMiseDeCote").ToList();
            var parFil = methodes.FirstOrDefault(x => x.GetParameters()[0].ParameterType == typeof(IReadOnlyList<(bool, string?)>));
            var parEleve = methodes.FirstOrDefault(x => x.GetParameters()[0].ParameterType == typeof(IReadOnlyList<string?>));
            object Ferme(params (bool Prof, string Contenu)[] fil)
            {
                if (parFil is not null) return parFil.Invoke(null, [fil.Select(x => (x.Prof, (string?)x.Contenu)).ToList()])!;
                if (parEleve is not null) return parEleve.Invoke(null, [fil.Where(x => !x.Prof).Select(x => (string?)x.Contenu).ToList()])!;
                return "absent";
            }
            Ecrire("NouvelleVersionDuTexte.DicteeMiseDeCote.eleve", Eleves.Value, m => Ferme((true, accueil), (false, m.Texte)));
            Ecrire("NouvelleVersionDuTexte.DicteeMiseDeCote.nouvelle-dictee-apres.eleve", Eleves.Value,
                m => Ferme((true, accueil), (false, m.Texte), (true, dicte), (false, "sac pot ru"), (true, comparaison), (false, "rue")));
        }

        // ------------------------------------------------------------------ audit espagnol 2, D6/D14 : question en attente

        /// <summary>
        /// D6/D14 : QuestionEnAttente (lu par réflexion : « absent » dans les versions qui ne l'ont pas). « .eleve » : chaque
        /// message élève face à une question d'exercice en attente (maths, langue) ; « .prof » : la question en attente lue
        /// dans chaque message prof, face à une question de l'élève fixe.
        /// </summary>
        [Fact]
        public void QuestionEnAttente_instantane()
        {
            var type = typeof(ReponseCourte).Assembly.GetType("SchoolWebApp.Api.Services.QuestionEnAttente");
            var concerne = type?.GetMethod("Concerne", BindingFlags.Public | BindingFlags.Static);
            object? Q(string eleve, string prof) => concerne is null ? "absent" : concerne.Invoke(null, [eleve, prof]);
            Ecrire("QuestionEnAttente.Concerne.maths.eleve", Eleves.Value, m => Q(m.Texte, Question));
            Ecrire("QuestionEnAttente.Concerne.espagnol.eleve", Eleves.Value,
                m => Q(m.Texte, "¡Sí, muy bien! Y ahora : comment dit-on « vert » en espagnol ?"));
            Ecrire("QuestionEnAttente.Concerne.prof", Profs.Value,
                m => Q("Attends, pourquoi on dit « el agua » alors que agua c'est féminin ?", m.Texte));
        }

        // ------------------------------------------------------------------ #111 KO lot 14 (Mins) : micro sans reproche d'accent

        /// <summary>
        /// #111 KO lot 14 : (1) le fait de langue AU MICRO avec « frances » en attente d'un tableau d'avant (tableau affiché
        /// sans ✗) ; (2) pire cas de la garde de sortie MicroSansReprocheGarde allumée sur TOUS les messages du prof (en
        /// prod : espagnol dit au micro seulement). Garde lue par réflexion : « absent » sur une version qui ne l'a pas.
        /// </summary>
        [Fact]
        public void MicroSansReproche111Lot14_instantane()
        {
            var fil = new List<(string Role, string? Contenu)>
            {
                ("user", "Hablo un poco español y frances."),
                ("assistant", "Presque ! [ARDOISE]\nHablo un poco español y frances.\n✗ « frances » : il manque un accent écrit\n[/ARDOISE]\nRéécris ce mot."),
                ("user", "on garde frances pour plus tard"),
                ("assistant", "D'accord. [ARDOISE]\n¿Hablas otros idiomas?\n[/ARDOISE]\n¿Hablas otros idiomas?"),
            };
            var t = LangueEtrangereAuTour.TableauAffiche(fil);
            Ecrire("LangueEtrangereAuTour.Fait.espagnol-micro-frances-en-attente.eleve", Eleves.Value,
                m => LangueEtrangereAuTour.Fait("agent-espagnol", "CINQUIEME", m.Texte, fil[^1].Contenu, null, true,
                    porteurDuTableau: t.Porteur, reponsesDepuisLeTableau: t.ReponsesDepuis, fil: fil));
            var type = typeof(LangueEtrangereAuTour).Assembly.GetType("SchoolWebApp.Api.Services.MicroSansReprocheGarde");
            var depuis = type?.GetMethod("Depuis", BindingFlags.Public | BindingFlags.Static);
            Ecrire("MicroSansReprocheGarde.prof", Profs.Value, m =>
            {
                if (depuis is null) return "absent";
                var g = depuis.Invoke(null, ["agent-espagnol", "x\n\n[DIT AU MICRO]", false])!;
                var passer = (string)type!.GetMethod("Passer")!.Invoke(g, [m.Texte])!;
                var fin = (string)type.GetMethod("Terminer")!.Invoke(g, null)!;
                return Reecrit(m.Texte, passer + fin);
            });

            // #119 (lot 15) : « after moi » → « après moi » en sortie (absent avant : la base n'a pas la classe).
            var typeAnglais = typeof(LangueEtrangereAuTour).Assembly.GetType("SchoolWebApp.Api.Services.ConsigneSansAnglaisGarde");
            var depuisAnglais = typeAnglais?.GetMethod("Depuis", BindingFlags.Public | BindingFlags.Static);
            Ecrire("ConsigneSansAnglaisGarde.prof", Profs.Value, m =>
            {
                if (depuisAnglais is null) return Reecrit(m.Texte, m.Texte);
                var g = depuisAnglais.Invoke(null, ["agent-espagnol"])!;
                var passer = (string)typeAnglais!.GetMethod("Passer")!.Invoke(g, [m.Texte])!;
                var fin = (string)typeAnglais.GetMethod("Terminer")!.Invoke(g, null)!;
                return Reecrit(m.Texte, passer + fin);
            });
        }

        // ------------------------------------------------------------------ #79 : le dessin annoncé, absent du tableau

        /// <summary>
        /// #79 (générique, 04/12/2026) : chaque message prof SEUL (son propre tableau) déclenche-t-il le fait « le tableau ne
        /// montre aucun dessin » ? Résultat : oui/null, en maths, autre matière, français/anglais. Absent avant (la base n'a
        /// pas la fonction).
        /// </summary>
        [Fact]
        public void DessinAbsent_instantane()
        {
            var fait = typeof(LecteurFigure).GetMethods(BindingFlags.Public | BindingFlags.Static)
                .FirstOrDefault(x => x.Name == "FaitDessinAbsent" && x.GetParameters().Length == 3);
            object? Lire(Message m, bool maths, bool images) => fait is null ? "absent"
                : fait.Invoke(null, [new List<string?> { m.Texte }, maths, images]) is null ? null : "oui";
            Ecrire("LecteurFigure.FaitDessinAbsent.maths.prof", Profs.Value, m => Lire(m, true, false));
            Ecrire("LecteurFigure.FaitDessinAbsent.autre-matiere.prof", Profs.Value, m => Lire(m, false, false));
            Ecrire("LecteurFigure.FaitDessinAbsent.francais-anglais.prof", Profs.Value, m => Lire(m, false, true));
        }
    }
}
