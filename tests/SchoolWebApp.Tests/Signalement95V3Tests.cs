using System.Text;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #95 v3 — 🔴 d'Omar sur 7aa2ec0 : une annonce d'écoute ne doit JAMAIS laisser passer une correction explicite, SA
    /// phrase corrigée ni D10 (« yo me »). L'écoute n'exempte que la règle inversée (SondesOmar95d.cs + sonde d'Ismail).
    /// </summary>
    public class Signalement95V3Tests
    {
        private static List<(string Role, string? Contenu)> Fil(params (string Role, string Contenu)[] m) =>
            m.Select(x => (x.Role, (string?)x.Contenu)).ToList();

        private static string Filtrer(FormeJusteGarde garde, string sortie, int taille = 7)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += taille) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        private static readonly List<(string Role, string? Contenu)> Fil2de = Fil(("user", "El sabado vi una pelicula."),
            ("assistant", "Buen intento.\n\n[ARDOISE]\nEl sabado vi una pelicula.\n✗ « sabado » : il manque un accent écrit\n✗ « pelicula » : il manque un accent écrit\n[/ARDOISE]\n\n¿Dónde va el acento?"));

        private static readonly List<(string Role, string? Contenu)> FilD10 = Fil(
            ("assistant", "[TABLEAU_EFFACE]\n\n¡Hola Léa! ¿Qué quieres trabajar hoy?"), ("user", "Yo se ducho por la mañana."),
            ("assistant", "Regarde ta phrase, Léa :\n\n[ARDOISE]\nYo se ducho por la mañana.\n✗ « se » : ce pronom ne va pas avec « yo »\n[/ARDOISE]\n\n¿Qué pronombre va con « yo »?"));

        [Theory]
        [InlineData("[ES]Escucha bien: se escribe « película », con tilde.[/ES]")]
        [InlineData("[ES]Escucha, Adam.[/ES] [ES]Se escribe « sábado » y « película ».[/ES]")]
        [InlineData("[ES]Escucha, Adam.[/ES]\n\n[ES]Película lleva tilde: pe-lí-cu-la.[/ES]")]
        [InlineData("[ES]Escucha bien tu frase corregida.[/ES]\n\n[ES]El sábado vi una película.[/ES]")]
        [InlineData("Répète après moi : [ES]El sábado vi una película.[/ES]")]
        [InlineData("Écoute bien.\n\n[ES]El sábado vi una película.[/ES]\n\nC'est ta phrase corrigée, tu vois la différence ?")]
        [InlineData("Écoute : [ES]Con tilde: « película ».[/ES]")]
        public void Ecoute_ne_laisse_pas_passer_la_correction(string sortie)
        {
            var r = Filtrer(FormeJusteGarde.Pour(Fil2de, "No sé.")!, sortie);
            Assert.DoesNotContain("sábado", r);
            Assert.DoesNotContain("película", r, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Conversation_apres_une_annonce_d_ecoute_reste_intacte()
        {
            const string s = "[ES]Vamos a escuchar música.[/ES] [ES]¿Qué película viste?[/ES]";
            Assert.Equal(s, Filtrer(FormeJusteGarde.Pour(Fil2de, "No sé.")!, s));
        }

        [Theory]
        [InlineData("[ES]Escucha: yo me ducho por la mañana.[/ES]")]
        [InlineData("[ES]Escucha bien.[/ES] [ES]Yo me ducho, tú te duchas, él se ducha.[/ES]")]
        [InlineData("Répète après moi : [ES]Yo me ducho por la mañana.[/ES]")]
        public void D10_reste_garde_dans_une_ecoute(string sortie)
        {
            var r = Filtrer(FormeJusteGarde.Pour(FilD10, "No sé.")!, sortie);
            Assert.DoesNotContain("yo me", r, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Sonde_Ismail_ecoute_de_sa_phrase_corrigee_gardee()
        {
            var fil = Fil(("user", "Ayer mi padre comio en casa."),
                ("assistant", "[ARDOISE]\nAyer mi padre comio en casa.\n✗ « comio » : il manque un accent écrit\n[/ARDOISE]\n¿Lo corriges?"));
            var r = Filtrer(FormeJusteGarde.Pour(fil, "je sais pas")!, "Écoute bien : [ES]Ayer mi padre comió en casa.[/ES] Répète.");
            Assert.DoesNotContain("comió", r);
        }
    }
}
