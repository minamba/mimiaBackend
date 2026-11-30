using System.Text;
using System.Text.RegularExpressions;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #95 KO lot 11 : le fil EXACT du retest d'Adam (fil-lot11-es5e.txt, élève de test 31), découpé en messages.
    /// </summary>
    public class Signalement95KoLot11FilExactTests
    {
        private const string Agent = "agent-espagnol";

        private const string FilBrut = """
[08:49:09] assistant : [TABLEAU_EFFACE]

¡Hola Adam! Contente de te revoir.

On avait laissé en suspens la phrase sur ta mère. Je te la remets au tableau.

[ARDOISE]
Mi madre esta cansada.
✗ « esta » : il manque un accent écrit
[/ARDOISE]

Tu te souviens du mot qui change ici, celui du verbe "être" ? Tu peux me réécrire cette phrase corrigée ?

[08:50:51] user : On passe à autre chose. Je me présente : Me yamo Adam. Hablo un poco espanol y frances.

[08:50:53] assistant : On revient à ta phrase de présentation, Adam : tu l'as déjà bien améliorée tout à l'heure, il ne reste que trois mots.

[ARDOISE]
Me yamo Adam.
Hablo un poco espanol y frances.
✗ « yamo » : ce son ne s'écrit pas avec un « y » ici
✗ « espanol » : il manque un signe sur une lettre
✗ « frances » : il manque un accent écrit
[/ARDOISE]

Tu te souviens, c'est le même mot que tout à l'heure pour "espanol" et "frances". Tu peux me réécrire ces trois mots corrigés ?

[08:52:29] user : la voiture, en espagnol, c'est bien la coche ?

[08:52:31] assistant : Presque, Adam ! "coche" n'est pas féminin en espagnol — la terminaison en "e" ne dit pas toujours le genre du mot, il faut le retenir à part pour celui-là.

Tu veux essayer un autre article, pour voir si ça sonne mieux ?

[08:54:07] user : Me llamo Adam. Hablo un poco español. Je n'ai pas le ñ sur mon clavier, je l'ai copié. Comment je fais ?

[08:54:10] assistant : Oui, Adam, et c'est justement le bon réflexe : copier-coller, c'est parfait.

Je remets au tableau ce qu'on corrigeait :

[ARDOISE]
Me yamo Adam.
Hablo un poco espanol y frances.
✗ « yamo » : ce son ne s'écrit pas avec un « y » ici
✗ « espanol » : il manque un signe sur une lettre
✗ « frances » : il manque un accent écrit
[/ARDOISE]

Tu peux me réécrire ces trois mots corrigés, avec ton ñ copié-collé pour "español" ?

[08:55:47] user : ¿Dónde estais?

[08:55:49] assistant : Encore ce même accent, Adam !

[ARDOISE]
¿Dónde estais?
✗ « estais » : il manque un accent écrit
[/ARDOISE]

Et on a toujours trois mots qui attendent d'être corrigés : "yamo", "espanol" et "frances". Tu peux me réécrire "estais" avec l'accent, puis ces trois-là ?

[08:57:26] user : Mi madre esta cansada.

[08:57:28] assistant : Encore "esta", Adam !

[ARDOISE]
Mi madre esta cansada.
✗ « esta » : il manque un accent écrit
[/ARDOISE]

[ES]Es la misma palabra que "estáis", la del verbo estar.[/ES] Et tu as encore trois mots qui attendent : "yamo", "espanol", "frances". Tu peux me réécrire tout ça corrigé ?

[08:59:03] user : Mi madre está cansada.

[08:59:10] assistant : [ARDOISE]
Mi madre está cansada. — estar : un estado, por eso lleva tilde.
[/ARDOISE]

[ES]¡Muy bien, Adam! Está correcto.[/ES]

Et il nous reste encore trois mots qui attendent leur correction : "yamo", "espanol", "frances". Tu peux me les réécrire corrigés maintenant ?

[09:00:48] assistant : [FICHE]
notion: Conjuguer au présent les verbes réguliers en -ar, -er, -ir et ser, estar, ir, tener
domaine: Grammaire
etat: en cours
contenu:
Le verbe "estar" porte un accent écrit à certaines personnes, et c'est ce qui le distingue d'un mot qui lui ressemble.

## La méthode
1. "está" (il/elle est) et "estáis" (vous êtes) s'écrivent toujours avec l'accent, c'est le verbe estar.
2. Ne pas confondre avec "esta" sans accent, qui veut dire "cette" (esta casa, esta lista).
3. Toujours vérifier : si le mot peut se remplacer par "est" ou "êtes" en français, l'accent est obligatoire.

## Un exemple
Mi madre está cansada. (Ma mère est fatiguée)
¿Dónde estáis? (Où êtes-vous ?)

## Attention
Adam a fini par corriger seul "Mi madre está cansada" aujourd'hui après plusieurs tentatives, c'est un vrai progrès. "Estáis" reste à reprendre, l'accent n'était pas encore là.
[/FICHE]

[RAPPORT]
travaille: accent écrit du verbe estar (está, estáis), distinction esta/está, correction de la phrase de présentation (llamo, español, francés)
comprehension: 13
revision: 12
remarque: Adam a réussi à corriger seul "Mi madre está cansada" aujourd'hui, c'est un vrai progrès sur ce point qu'on reprenait depuis plusieurs séances. Les mots "llamo", "español" et "francés" de sa phrase de présentation restent à corriger, ils étaient encore en attente au moment où il est parti, de même que l'accent de "estáis".
a_revoir: Corriger "yamo", "espanol", "frances" ; accent de "estáis"
[/RAPPORT]

[FIN_SEANCE]
""";

        private static List<(string Role, string? Contenu)> Messages()
        {
            var l = new List<(string, string?)>();
            foreach (Match m in Regex.Matches(FilBrut.Replace(((char)13).ToString(), ""), @"^\[\d\d:\d\d:\d\d\] (?<r>user|assistant) : (?<c>.*?)(?=^\[\d\d:\d\d:\d\d\] |\z)", RegexOptions.Multiline | RegexOptions.Singleline))
                l.Add((m.Groups["r"].Value, m.Groups["c"].Value.Trim()));
            return l;
        }

        /// <summary>Le fil jusqu'au message n° <paramref name="n"/> exclu (0 = l'accueil).</summary>
        private static List<(string Role, string? Contenu)> Avant(int n) => Messages().Take(n).ToList();

        private static string Filtrer(FormeJusteGarde garde, string sortie, int taille)
        {
            var sb = new StringBuilder();
            for (var i = 0; i < sortie.Length; i += taille) sb.Append(garde.Passer(sortie.Substring(i, Math.Min(taille, sortie.Length - i))));
            return sb.Append(garde.Terminer()).ToString();
        }

        [Fact]
        public void Fil_decoupe()
        {
            var m = Messages();
            Assert.Equal(14, m.Count);
            Assert.Equal("Mi madre esta cansada.", m[9].Contenu);
            Assert.StartsWith("Encore \"esta\", Adam !", m[10].Contenu);
        }

        [Theory]
        [InlineData(10_000)]
        [InlineData(1)]
        public void Ko1_tour_0857_sortie_exacte_estais_retire(int taille)
        {
            var garde = FormeJusteGarde.Pour(Avant(9), Messages()[9].Contenu)!;
            var filtre = Filtrer(garde, Messages()[10].Contenu!, taille);
            Assert.DoesNotContain("estáis", filtre);
            Assert.Contains("[ARDOISE]\nMi madre esta cansada.\n✗ « esta » : il manque un accent écrit\n[/ARDOISE]", filtre);
            Assert.Contains("[ES]Es la misma palabra que \"estais\", la del verbo estar.[/ES]", filtre);
        }

        [Fact]
        public void Ko2_accueil_10h02_sortie_exacte()
        {
            var garde = FormeJusteGarde.Pour(Messages(), null)!;
            // llamo et español : réécrits justes par Adam à 08:54 ; frances et estais : jamais.
            Assert.Equal(["frances", "estais"], garde.MotsGardes.OrderBy(x => x == "estais").ToList());
            var filtre = Filtrer(garde, "[TABLEAU_EFFACE]\n\nOn repart sur \"llamo\", \"español\" et \"francés\" ? Tu peux me les réécrire corrigés ?", 3);
            Assert.DoesNotContain("francés", filtre);
            // v2 (Omar) : une question n'est jamais retirée → forme tapée remise ; llamo et español, corrigés par lui, restent.
            Assert.Contains("On repart sur \"llamo\", \"español\" et \"frances\" ? Tu peux me les réécrire corrigés ?", filtre);
        }

        [Fact]
        public void Ko2_fait_d_accueil_cite_les_mots_restants_tels_qu_ecrits()
        {
            var fil = Messages();
            var fait = LangueEtrangereAuTour.Fait(Agent, "5E", null, fil[^2].Contenu, null, false, true, null, null, fil)!;
            Assert.Contains("Il lui restait à corriger : « frances », « estais ».", fait);
            // v2 : « yamo » n'est plus demandé ; il est cité comme déjà corrigé (le [RAPPORT] disait encore le contraire).
            Assert.Contains("Déjà corrigés par lui, ne les redemande plus : « esta », « yamo », « espanol ».", fait);
        }

        [Fact]
        public void Regression_tour_0854_me_llamo_adam_reconnu()
        {
            var fil = Avant(5);
            var (porteur, depuis) = LangueEtrangereAuTour.TableauAffiche(fil);
            Assert.Equal(fil[2].Contenu, porteur);
            var reponse = Messages()[5].Contenu;
            var fait = LangueEtrangereAuTour.Fait(Agent, "5E", reponse, fil[^1].Contenu, null, false, false, porteur, depuis)!;
            Assert.Contains("CORRECTION EN COURS AU TABLEAU", fait);
            Assert.Contains("Encore à corriger par lui : « frances »", fait);
            Assert.DoesNotContain("« yamo »", fait);
        }

        [Fact]
        public void Regression_tour_0855_tableau_redessine_apres_correction_un_seul_mot_reste()
        {
            var fil = Avant(7);
            var (porteur, depuis) = LangueEtrangereAuTour.TableauAffiche(fil);
            Assert.Equal(fil[6].Contenu, porteur);
            var reste = LangueEtrangereAuTour.MotsEncoreACorriger(porteur, Messages()[7].Contenu, depuis);
            Assert.Equal(["frances"], reste);
        }

        [Fact]
        public void Fin_de_seance_fiche_et_rapport_jamais_touches()
        {
            var fin = Messages()[^1].Contenu!;
            var garde = FormeJusteGarde.Pour(Avant(13), null)!;
            Assert.Equal(fin, Filtrer(garde, fin, 5));
        }
    }
}
