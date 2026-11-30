using System.Text;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #95 KO lot 15 v2 — les 2 🟠 d'Omar sur 2d65b2e.
    /// 1. Textes cachés ou seulement écoutés : JAMAIS réécrits (blocs de bilan de #113 même mal écrits, [ES] qui suit une
    ///    annonce d'écoute dans son propre [ES], modèle « Répète après moi / Repite… : [ES]…[/ES] »).
    /// 2. Mots courants en attente (sábado, año, España…) gardés dès que la phrase parle d'écriture, cités seuls, ou à côté
    ///    d'une autre forme juste en attente ; libres en conversation.
    /// </summary>
    public class Signalement95KoLot15V2Tests
    {
        private static List<(string Role, string? Contenu)> Fil(params (string Role, string Contenu)[] m) =>
            m.Select(x => (x.Role, (string?)x.Contenu)).ToList();

        private static string Filtrer(FormeJusteGarde garde, string sortie, int taille = 7)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += taille) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        // ------------------------------------------------ 🟠 1 : textes cachés ou écoutés (SondesOmar95b + section 4)

        private static readonly List<(string Role, string? Contenu)> FilCompr = Fil(
            ("user", "Desayuno rapido y mi hermana es pequena."),
            ("assistant", "[ARDOISE]\nDesayuno rapido y mi hermana es pequena.\n✗ « rapido » : il manque un accent écrit\n"
                + "✗ « pequena » : il manque un signe sur une lettre\n[/ARDOISE]\n¿Lo corriges?"));

        public static IEnumerable<object[]> TextesEcoutesOuCaches()
        {
            var cas = new[]
            {
                "[ES]¡Vale, vamos a hacer una comprensión oral! Escucha bien, te voy a leer un texto corto.[/ES]\n\n[ES]Pedro se levantó temprano. Desayunó rápido y fue a la escuela.[/ES]\n\n¿Qué entendiste de la historia?",
                "[ES]Ahora volvemos a la comprensión oral de antes. Voy a leer otra vez el texto. Escucha bien.[/ES]\n\n[ES]Mi hermano se ducha rápido y desayuna.[/ES]\n\n¿Qué hace el hermano?",
                "[ES]Ahora volvemos a la historia de la hermana. Te la leo otra vez.[/ES]\n\n[ES]Mi hermana pequeña se levantó temprano y desayunó rápido.[/ES]\n\n¿Qué hizo la hermana?",
                "Écoute bien ce petit texte.\n\n[ES]Mi hermana pequeña desayuna rápido.[/ES]\n\n¿Qué hace?",
                "Écoute bien : [ES]Mi hermana pequeña desayuna rápido.[/ES] ¿Qué hace?",
                "Très bien.\n\n[COMPREHENSION_ORAL]\nlangue: es\npassage:\nPedro desayunó rápido.\nreponse:\nPedro olvidó su mochila.\ncomprehension:\nbien\n[/COMPREHENSION_ORAL]",
                "Très bien.\n\n[COMPREHENSION_ORALE]\nlangue: es\npassage:\nPedro desayunó rápido.\nreponse:\nPedro olvidó su mochila.\ncomprehension:\nbien\n[/COMPREHENSION_ORALE]",
                "[EXPRESSION_ORALE]\nphrase: Mi hermana pequeña\nprononciation: bien\n[/EXPRESSION_ORALE]",
                "[EXPRESSION_ECRITE]\ntexte: Desayuno rápido.\n[/EXPRESSION_ECRITE]",
                "[DICTEE_CORRIGEE]\ntexte: Mi hermana pequeña desayuna rápido.\n[/DICTEE_CORRIGEE]",
                "[EVALUATION_PREVUE]\nnotion: Mi hermana pequeña\n[/EVALUATION_PREVUE]",
            };
            foreach (var s in cas)
            {
                yield return [s, false];
                yield return [s, true];
            }
        }

        [Theory]
        [MemberData(nameof(TextesEcoutesOuCaches))]
        public void Textes_ecoutes_ou_caches_jamais_reecrits(string sortie, bool accueil)
        {
            var garde = FormeJusteGarde.Pour(FilCompr, accueil ? null : "No sé.", accueil)!;
            Assert.Equal(sortie, Filtrer(garde, sortie));
        }

        private static readonly List<(string Role, string? Contenu)> Fil2de = Fil(
            ("user", "Ayer mi padre comio en casa. El sabado vi una pelicula."),
            ("assistant", "Buen intento.\n\n[ARDOISE]\nAyer mi padre comio en casa. El sabado vi una pelicula.\n"
                + "✗ « comio » : il manque un accent écrit\n✗ « sabado » : il manque un accent écrit\n✗ « pelicula » : il manque un accent écrit\n[/ARDOISE]\n\n¿Dónde va el acento?"));

        [Theory]
        [InlineData("Repite después de mí: [ES]Vi una película con mis amigos.[/ES]")]
        public void Modele_de_repetition_D7_jamais_reecrit(string sortie)
        {
            Assert.Equal(sortie, Filtrer(FormeJusteGarde.Pour(Fil2de, "No sé.")!, sortie));
        }

        // #95 v3 (🔴 d'Omar) : test inversé. Un passage écouté qui reprend SA phrase corrigée donne la réponse : gardé.
        [Theory]
        [InlineData("Répète après moi : [ES]El sábado vi una película.[/ES]")]
        [InlineData("Écoute et répète : [ES]El sábado vi una película.[/ES]")]
        public void Passage_ecoute_qui_reprend_sa_phrase_est_garde(string sortie)
        {
            var r = Filtrer(FormeJusteGarde.Pour(Fil2de, "No sé.")!, sortie);
            Assert.DoesNotContain("sábado", r);
            Assert.DoesNotContain("película", r);
        }

        [Fact]
        public void Apres_le_passage_ecoute_la_question_hors_balise_reste_gardee()
        {
            // L'écoute s'arrête à la 1re phrase hors balise : un commentaire qui redonne le mot n'est pas exempté.
            const string s = "Escucha bien.[/ES]\n\n[ES]Vimos una película.[/ES]\n\nTu as écrit pelicula : il manque un accent sur película.";
            var r = Filtrer(FormeJusteGarde.Pour(Fil2de, "No sé.")!, "[ES]" + s);
            Assert.Contains("[ES]Vimos una película.[/ES]", r);
            Assert.DoesNotContain("accent sur película", r);
        }

        // ------------------------------------------------ 🟠 2 : mots courants (SondesOmar95c)

        private static readonly List<(string Role, string? Contenu)> FilSabado = Fil(
            ("user", "El sabado vi una pelicula."),
            ("assistant", "Buen intento.\n\n[ARDOISE]\nEl sabado vi una pelicula.\n✗ « sabado » : il manque un accent écrit\n"
                + "✗ « pelicula » : il manque un accent écrit\n[/ARDOISE]\n\n¿Dónde va el acento?"));

        private static readonly List<(string Role, string? Contenu)> Fil5e = Fil(
            ("user", "Mi madre esta cansada. El proximo ano voy a Espana."),
            ("assistant", "[ARDOISE]\nMi madre esta cansada. El proximo ano voy a Espana.\n✗ « esta » : il manque un accent écrit\n"
                + "✗ « proximo » : il manque un accent écrit\n✗ « ano » : il manque un signe sur une lettre\n"
                + "✗ « Espana » : il manque un signe sur une lettre\n[/ARDOISE]\n¿Lo corriges?"));

        [Theory]
        [InlineData("[ES]Cuenta las sílabas de sábado y película: ¿dónde cae el acento?[/ES]")]
        [InlineData("Compte les syllabes de sábado : où tombe l'accent ?")]
        [InlineData("Que penses-tu de sábado ? Il lui manque un accent.")]
        [InlineData("Mira sábado: ¿dónde cae el acento?")]
        [InlineData("Fíjate en la palabra sábado.")]
        [InlineData("¿Y sábado? ¿Lleva tilde?")]
        [InlineData("Piensa en sábado: sá-ba-do.")]
        [InlineData("Regarde bien sábado : il lui manque quelque chose.")]
        [InlineData("La syllabe tonique de sábado est la première.")]
        public void Mot_courant_dont_on_parle_l_ecriture_reste_garde_2de(string sortie)
        {
            var r = Filtrer(FormeJusteGarde.Pour(FilSabado, "No sé.")!, sortie);
            Assert.DoesNotContain("sábado", r, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("película", r, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Mots_courants_dont_on_parle_l_ecriture_restent_gardes_5e()
        {
            var r = Filtrer(FormeJusteGarde.Pour(Fil5e, "No sé.")!, "Revisa año y España: les falta una letra.");
            Assert.DoesNotContain("año", r);
            Assert.DoesNotContain("España", r);
        }

        [Theory]
        [InlineData("¿Cómo está tu hermano?")]
        [InlineData("Vale, ¿y qué hiciste el sábado por la tarde?")]
        [InlineData("El sábado pasado fui al cine.")]
        [InlineData("Hoy es sábado.")]
        public void Mot_courant_en_conversation_reste_libre(string sortie)
        {
            var fil = Fil(("user", "Mi madre esta cansada. El sabado fui al cine."),
                ("assistant", "[ARDOISE]\nMi madre esta cansada. El sabado fui al cine.\n✗ « esta » : il manque un accent écrit\n"
                    + "✗ « sabado » : il manque un accent écrit\n[/ARDOISE]\n¿Lo corriges?"));
            Assert.Equal(sortie, Filtrer(FormeJusteGarde.Pour(fil, "No sé.")!, sortie));
        }
    }
}
