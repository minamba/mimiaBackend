using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #89 KO lot 11 v2 (CORRIGER d'Omar, 30/11/2026) : la mise de côté de la dictée ne ferme que la correction ouverte
    /// AVANT le message qui la laisse ; une demande de NOUVELLE dictée dans le même message ne met pas la suivante de côté
    /// (régression #105/#107/#108/#112 évitée). Messages du corpus réel (revues/corpus/messages-eleve.json), sans retouche.
    /// Même calcul que ChatViewModelBuilder : EtatCorrection sur les messages du prof, puis DicteeMiseDeCote(fil).
    /// </summary>
    public class Signalement89KoLot11V2Tests
    {
        private const string Accueil = "Bonjour ! On reprend ta dictée de mots.\n[DICTEE_AU_TABLEAU]26[/DICTEE_AU_TABLEAU]\nErreur n°3, « chat » : regarde la fin du mot.";
        private const string NouvelleCorpus = "On laisse cette vieille dictée. Je voudrais une nouvelle petite dictée de 3 mots s'il te plaît.";
        private const string MotsCorpus = "Non, pas une dictée de phrases, une dictée de mots";
        private const string Dicte = "D'accord ! [DICTEE]sac pot rue[/DICTEE] Écris les trois mots.";
        private const string Comparaison = "Voyons ta copie.\n[ARDOISE]\nLa dictée\nsac pot rue\nTa copie\nsac pot ru\n[/ARDOISE]\nErreur n°1, « rue » : il manque une lettre muette à la fin.";

        // Fil de l'élève (le message du tour en dernier), même construction que le builder.
        private static bool Fermee(params (bool Prof, string Contenu)[] fil)
        {
            var etat = LecteurDictee.EtatCorrection(fil.Where(m => m.Prof).Select(m => (string?)m.Contenu));
            Assert.True(etat.Ouverte); // la correction en jeu est bien ouverte
            return NouvelleVersionDuTexte.DicteeMiseDeCote(fil.Select(m => (m.Prof, (string?)m.Contenu)).ToList());
        }

        [Theory]
        [InlineData(NouvelleCorpus)]
        [InlineData(MotsCorpus)]
        public void Nouvelle_dictee_demandee_dictee_puis_corrigee_la_correction_reste_ouverte(string demande)
        {
            // Accueil (vieille dictée ouverte) → demande → dictée → copie rendue → tableau de comparaison → réponses.
            Assert.False(Fermee((true, Accueil), (false, demande), (true, Dicte), (false, "sac pot ru"),
                (true, Comparaison), (false, "rue")));
            Assert.False(Fermee((true, Accueil), (false, demande), (true, Dicte), (false, "sac pot ru"),
                (true, Comparaison), (false, "rue"), (true, "Bien joué, « rue » !"), (false, "d'accord")));
        }

        [Fact]
        public void Message_qui_laisse_puis_demande_une_nouvelle_dictee_ne_la_met_pas_de_cote_meme_seul()
        {
            Assert.False(NouvelleVersionDuTexte.DicteeMiseDeCote([NouvelleCorpus]));
            Assert.False(NouvelleVersionDuTexte.DicteeMiseDeCote([MotsCorpus]));
            Assert.False(NouvelleVersionDuTexte.DicteeMiseDeCote(["on arrête cette dictée et on en fait une nouvelle"]));
            // Contre-cas : laisser sans nouvelle dictée reste une mise de côté.
            Assert.True(NouvelleVersionDuTexte.DicteeMiseDeCote(["On laisse cette vieille dictée. Écris-moi une petite phrase au tableau, je vais la recopier."]));
            Assert.True(NouvelleVersionDuTexte.DicteeMiseDeCote(["on laisse cette autre dictée, je veux écrire une histoire"]));
        }

        [Fact]
        public void Laissee_avant_une_correction_ouverte_ensuite_sans_demande_de_nouvelle_dictee_reste_ouverte()
        {
            // Isole la garde d'ordre (sans le mot « nouvelle ») : la correction s'ouvre APRÈS la mise de côté.
            Assert.False(Fermee((true, "D'accord."), (false, "on arrête la dictée"), (true, Dicte),
                (false, "sac pot ru"), (true, Comparaison), (false, "rue")));
        }

        [Fact]
        public void Fil_exact_du_lot_11_toujours_ferme_a_chaque_tour()
        {
            const string M1 = "On laisse la dictée. Je voudrais écrire la suite d'une petite histoire sur un chat, je l'écris et tu m'aides à corriger.";
            const string P1 = "D'accord, on garde l'erreur n°3 pour tout à l'heure, on part sur ton histoire du chat !\n\n[ARDOISE]\nLe chat se réveille et il mange sa pâtée. Il est content.\nAprès, il va dormir dans son panier.\n[/ARDOISE]\n\nTu veux continuer l'histoire, ou reprendre le début avec moi ? Qu'est-ce que le chat fait ensuite ?";
            const string P3 = "Bien joué, « content » !\n\nErreur n°3, « chat » : il manque le « t » à la fin, muet comme dans « chaton ». Tu me réécris « chat » ?";
            var suite = new[] { "le chat se reveil et il mange sa pâté. il et content", "Je continue l'histoire : le chat se reveil et il mange sa pâté. il est content",
                "aprés il va dormire dans son panié", "dormir", "Maintenant écris-moi une petite phrase au tableau, je vais la recopier.",
                "chat. Et après, je voudrais faire une copie : tu écris une phrase au tableau et je la recopie." };
            var fil = new List<(bool, string)> { (true, Accueil), (false, M1) };
            Assert.True(Fermee([.. fil]));
            foreach (var m in suite)
            {
                fil.Add((true, fil.Count == 2 ? P1 : P3));
                fil.Add((false, m));
                Assert.True(Fermee([.. fil]), m);
            }
        }
    }
}
