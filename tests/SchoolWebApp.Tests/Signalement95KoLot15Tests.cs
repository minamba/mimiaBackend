using System.Text;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #95 KO au retest du lot 15 (Adam, 30/11, API 1.0.0+a7f4090) — CAUSE PROFONDE. Pendant la séance, FormeJusteGarde ne
    /// gardait une forme juste que dans une tournure de correction reconnue (EnCorrection : citée seule, « on écrit… »,
    /// voisins de SA phrase pour UN mot). Les formulations naturelles fuyaient : « Mi madre está cansada, c'est bien parti »
    /// (deux mots corrigés à la fois : la règle des voisins ne marchait que pour un) et « Compte les syllabes … pour sábado
    /// et película » (mots cités dans une phrase française). Règle inversée (comme D12 v3 à l'accueil) : toute forme juste
    /// d'un mot en attente est remise telle qu'il l'a écrite, sauf écoute annoncée, [DICTEE] et mots courants employés en
    /// espagnol (« ¿Cómo está tu hermano? »).
    /// </summary>
    public class Signalement95KoLot15Tests
    {
        private static List<(string Role, string? Contenu)> Fil(params (string Role, string Contenu)[] m) =>
            m.Select(x => (x.Role, (string?)x.Contenu)).ToList();

        private static string Filtrer(FormeJusteGarde garde, string sortie, int taille = 7)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += taille) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        // ------------------------------------------------ Cas 1 (5e, élève 31, 17h31) : message EXACT d'Adam

        private const string Message5e = "Autre chose : ma mère est fatiguée. Mi madre esta cansado hoy.";

        private const string Sortie5e =
            "Mi madre está cansada, c'est bien parti : la phrase a du sens, Adam. Mais deux mots sont encore à revoir.\n\n"
            + "[ARDOISE]\nMi madre esta cansado hoy.\n✗ « esta » : il manque l'accent écrit\n✗ « cansado » : accord\n[/ARDOISE]\n\n"
            + "Et pour \"cansado\", pense à \"madre\" : c'est féminin ou masculin ?";

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Cas1_5e_sa_phrase_corrigee_de_deux_mots_ne_sort_plus(int taille)
        {
            var garde = FormeJusteGarde.Pour([], Message5e)!;
            var sortie = Filtrer(garde, Sortie5e, taille);
            Assert.DoesNotContain("cansada", sortie);
            Assert.DoesNotContain("está", sortie);
            // La phrase est gardée, avec SES mots (jamais « et » à la place du verbe), le reste intact.
            Assert.Contains("Mi madre esta cansado, c'est bien parti : la phrase a du sens, Adam.", sortie);
            Assert.Contains("Et pour \"cansado\", pense à \"madre\" : c'est féminin ou masculin ?", sortie);
            Assert.Contains("✗ « cansado » : accord", sortie);
        }

        // ------------------------------------------------ Cas 2 (Seconde, élève 34, 17h43) : message EXACT d'Adam

        private static readonly List<(string Role, string? Contenu)> Fil2de = Fil(
            ("user", "El sabado vi una pelicula."),
            ("assistant", "Buen intento.\n\n[ARDOISE]\nEl sabado vi una pelicula.\n✗ « sabado » : il manque un accent écrit\n"
                + "✗ « pelicula » : il manque un accent écrit\n[/ARDOISE]\n\n¿Dónde va el acento?"));

        private const string Message2de = "Je ne sais pas trop. Et au fait, c'est quoi un medico ?";

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Cas2_2de_mots_cites_dans_l_indice_ne_sortent_plus(int taille)
        {
            var garde = FormeJusteGarde.Pour(Fil2de, Message2de)!;
            const string s = "Un médico, c'est un médecin. Compte les syllabes en partant de la fin pour sábado et película : "
                + "sur quelle syllabe tombe l'accent… ?";
            var sortie = Filtrer(garde, s, taille);
            Assert.DoesNotContain("sábado", sortie);
            Assert.DoesNotContain("película", sortie);
            Assert.Contains("pour sabado et pelicula : sur quelle syllabe tombe l'accent… ?", sortie);
            // Le mot de sa question en français reste libre (D8).
            Assert.Contains("Un médico, c'est un médecin.", sortie);
        }

        // ------------------------------------------------ Même famille (inventés)

        [Theory]
        [InlineData("Pense à película : où tombe l'accent ?")]
        [InlineData("Pour película, compte les syllabes.")]
        [InlineData("Regarde sábado dans ta phrase.")]
        [InlineData("[ES]El sábado vi una película.[/ES]")]
        [InlineData("Tu as écrit el sábado vi una película, presque.")]
        public void Famille_formes_justes_en_attente_jamais_donnees(string s)
        {
            var garde = FormeJusteGarde.Pour(Fil2de, "No sé.")!;
            var sortie = Filtrer(garde, s);
            Assert.DoesNotContain("película", sortie);
            Assert.DoesNotContain("sábado", sortie);
        }

        [Fact]
        public void S127_exemple_espagnol_du_prof_intact()
        {
            // #127 (règle figée par le coordinateur, 04/12) : un exemple ESPAGNOL du professeur n'est plus réécrit avec la
            // forme tapée (« película » passe) ; gardé jusqu'ici par la règle inversée de #95 lot 15.
            const string s = "Mira este ejemplo: Ana vio una película ayer.";
            Assert.Equal(s, Filtrer(FormeJusteGarde.Pour(Fil2de, "No sé.")!, s));
        }

        [Theory]
        [InlineData("¿Cómo está tu hermano?")]
        [InlineData("¿Qué hiciste el sábado por la tarde?")]
        public void Mots_courants_employes_en_espagnol_intacts(string s)
        {
            var fil = Fil(
                ("user", "Mi madre esta cansada. El sabado fui al cine."),
                ("assistant", "[ARDOISE]\nMi madre esta cansada. El sabado fui al cine.\n✗ « esta » : il manque un accent écrit\n"
                    + "✗ « sabado » : il manque un accent écrit\n[/ARDOISE]\n¿Lo corriges?"));
            var garde = FormeJusteGarde.Pour(fil, "No sé.")!;
            Assert.Equal(s, Filtrer(garde, s));
        }

        [Fact]
        public void Ecoute_annoncee_et_dictee_intactes_pendant_la_seance()
        {
            var garde = FormeJusteGarde.Pour(Fil2de, "No sé.")!;
            const string e = "Écoute bien : [ES]El sábado vimos una película muy buena.[/ES] ¿Qué vimos?";
            Assert.Equal(e, Filtrer(garde, e));
            var garde2 = FormeJusteGarde.Pour(Fil2de, "No sé.")!;
            const string d = "[DICTEE]El sábado vimos una película.[/DICTEE]";
            Assert.Equal(d, Filtrer(garde2, d));
        }

        [Fact]
        public void Mot_corrige_par_l_eleve_libre()
        {
            // Il vient de réécrire « película » : le professeur peut valider avec la forme juste.
            var garde = FormeJusteGarde.Pour(Fil2de, "El sabado vi una película.")!;
            const string s = "¡Bien! « película » está perfecta. Il reste le mot sábado.";
            var sortie = Filtrer(garde, s);
            Assert.Contains("película", sortie);
            Assert.DoesNotContain("sábado", sortie);
        }
    }
}
