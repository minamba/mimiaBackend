using System.Text;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #127 (Adam, prod 30/11, 5e espagnol) : à l'accueil, la phrase modèle à répéter sortait SANS ñ : « [ES]Mi padre habla
    /// espanol y francés.[/ES] ». Cause : la règle INVERSÉE de FormeJusteGarde (D12, puis #95) remettait la forme TAPÉE par
    /// l'élève (« espanol », ✗ encore en attente) dans une phrase espagnole du professeur. Règle figée : la règle inversée
    /// ne réécrit jamais une phrase espagnole du professeur ([ES] ou sans mot-outil français), sauf la phrase qui parle de SA
    /// phrase (D12) pour un mot non courant ; les phrases françaises qui citent sa réponse restent gardées.
    /// </summary>
    public class Signalement127EspanolSansEneTests
    {
        private static List<(string Role, string? Contenu)> Fil(params (string Role, string Contenu)[] m) =>
            m.Select(x => (x.Role, (string?)x.Contenu)).ToList();

        private static string Filtrer(FormeJusteGarde garde, string sortie, int taille = 7)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += taille) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        // Séance précédente : « espanol » tapé, ✗ au tableau, jamais réécrit juste (la répétition s'est faite au micro).
        private static readonly List<(string Role, string? Contenu)> FilLucia = Fil(
            ("assistant", "[TABLEAU_EFFACE]\n\n¡Hola! Preséntate en dos frases."),
            ("user", "Me llamo Adam. Hablo un poco espanol."),
            ("assistant", "Casi.\n\n[ARDOISE]\nMe llamo Adam. Hablo un poco espanol.\n✗ « espanol » : il manque un signe sur une lettre\n[/ARDOISE]\n\n"
                + "On passe à l'oral. Répète après moi : [ES]Mi padre habla español y francés.[/ES]"),
            ("assistant", "[RAPPORT]\ntravaille: se présenter\n[/RAPPORT]\n\n[FIN_SEANCE]"));

        /// <summary>Accueil EXACT vu par Adam (fil-lot16-5e-espagnol).</summary>
        private const string AccueilAdam =
            "Bonjour Adam ! On avait repris une phrase de répétition orale ensemble. Je te la redis : [ES]Mi padre habla español y francés.[/ES] "
            + "À toi, essaie de répéter cette phrase…";

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Accueil_exact_d_Adam_le_modele_ES_garde_son_ene(int taille)
        {
            var sortie = Filtrer(FormeJusteGarde.Pour(FilLucia, null, accueil: true)!, AccueilAdam, taille);
            Assert.Equal(AccueilAdam, sortie);
        }

        [Theory]
        // Corpus (lot 17) : phrases ESPAGNOLES du professeur, « español » mot de la conversation ou du modèle.
        [InlineData("[ES]Mi padre habla español y francés.[/ES]")]
        [InlineData("Escribe: [ES]Mi padre habla español y francés.[/ES] ¿Vale?")]
        [InlineData("[ES]Mira tu frase: \"Cómo se dice ir en pasado con yo?\" al principio de una pregunta en español falta un signo.[/ES]")]
        [InlineData("Antes de seguir, mira tu frase: \"Cómo se dice ir en pasado con yo?\" al principio de una pregunta en español falta un signo.")]
        [InlineData("¡Muy bien! Hoy hablamos en español de tu familia.")]
        public void Phrase_espagnole_du_prof_jamais_reecrite(string s)
        {
            foreach (var reponse in new[] { null, "No sé." })
                foreach (var taille in new[] { 1, 7, 5000 })
                    Assert.Equal(s, Filtrer(FormeJusteGarde.Pour(FilLucia, reponse, accueil: reponse is null)!, s, taille));
        }

        [Theory]
        // Phrases FRANÇAISES qui citent le mot en attente : la règle inversée vaut toujours (D12 / #95 lot 15).
        [InlineData("Regarde bien español dans ta phrase.")]
        [InlineData("Compte les lettres de español, il en manque une.")]
        public void Phrase_francaise_qui_cite_le_mot_reste_gardee(string s)
        {
            var sortie = Filtrer(FormeJusteGarde.Pour(FilLucia, "No sé.")!, s);
            Assert.DoesNotContain("español", sortie);
        }

        [Fact]
        public void Correction_explicite_dans_un_ES_reste_gardee()
        {
            // EnCorrection n'est pas la règle inversée : « se escribe « español » » donnerait la réponse.
            var sortie = Filtrer(FormeJusteGarde.Pour(FilLucia, "No sé.")!, "[ES]Se escribe « español », con tilde.[/ES]");
            Assert.DoesNotContain("español", sortie);
        }

        [Theory]
        [InlineData("Mi padre habla español y francés.", true)]
        [InlineData("Je te la redis : [ES]Mi padre habla español y francés.[/ES]", true)]
        [InlineData("Oui, parfait, \"Hablo un poco español\" avec le ñ, c'est tout bon !", false)]
        [InlineData("Je te la redis : [ES]Mi padre[/ES] habla español.", false)]
        public void Phrase_espagnole_detectee(string phrase, bool attendu) =>
            Assert.Equal(attendu, FormeJusteGarde.PhraseEspagnole(phrase, "español"));
    }
}
