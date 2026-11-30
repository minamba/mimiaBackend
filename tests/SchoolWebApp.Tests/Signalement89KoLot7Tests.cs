using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #89 KO au retest du lot 7 (Adam, 30/11/2026, CE1, rédaction) : rappels bien partis, mais Adrien ne relève que la
    /// majuscule et le point, recopie le texte propre avec « tout est juste », puis reproche « dormir » bien écrit.
    /// Messages ÉLÈVE copiés-collés du fil joint au signalement (fil-lot7-f89.txt), sans retouche.
    /// </summary>
    public class Signalement89KoLot7Tests
    {
        private const string Demande = "On laisse la dictée. Je voudrais écrire la suite d'une petite histoire sur un chat, je l'écris et tu m'aides à corriger.";
        private const string Texte1 = "le chat se reveil et il mange sa pâté. il et content";
        private const string Texte2 = "Je continue l'histoire : le chat se reveil et il mange sa pâté. il est content";
        private const string Texte3 = "aprés il va dormire dans son panié";
        private const string Mot = "dormir";

        // Même fenêtre que le builder : ses messages d'avant (le tour n'y est pas encore), les N derniers.
        private static List<string?> Avant(IEnumerable<string> eleve, int n) => eleve.TakeLast(n).Select(m => (string?)m).ToList();

        /// <summary>Le rappel que le builder ajoute au tour (même ordre if / else if), ou null.</summary>
        private static string? RappelDuTour(string message, List<string> avant)
        {
            if (NouvelleVersionDuTexte.Concerne(message, avant.LastOrDefault(), false, false)) return NouvelleVersionDuTexte.Rappel;
            if (NouvelleVersionDuTexte.TexteACorriger(message, Avant(avant, NouvelleVersionDuTexte.MessagesDeLaDemande - 1), false, false))
                return NouvelleVersionDuTexte.RappelTexteACorriger;
            if (NouvelleVersionDuTexte.MotRecorrige(message, Avant(avant, NouvelleVersionDuTexte.MessagesDeLaDemandePourUnMot), false, false))
                return NouvelleVersionDuTexte.RappelMotRecorrige;
            return null;
        }

        [Fact]
        public void Fil_exact_du_lot_7_chaque_tour_recoit_un_rappel_avec_la_relecture()
        {
            var avant = new List<string>();
            var rappels = new List<string?>();
            foreach (var m in new[] { Demande, Texte1, Texte2, Texte3, Mot })
            {
                rappels.Add(RappelDuTour(m, avant));
                avant.Add(m);
            }

            Assert.Null(rappels[0]);
            Assert.Equal(NouvelleVersionDuTexte.RappelTexteACorriger, rappels[1]);
            Assert.Equal(NouvelleVersionDuTexte.Rappel, rappels[2]);
            Assert.Equal(NouvelleVersionDuTexte.RappelTexteACorriger, rappels[3]);
            Assert.Equal(NouvelleVersionDuTexte.RappelMotRecorrige, rappels[4]); // avant : aucun (seulement ReponseCourte)
            foreach (var r in rappels.Skip(1))
            {
                Assert.Contains(RelectureCachee.Ouverture, r);
                Assert.Contains("tout est juste", r);
            }
        }

        [Theory]
        [InlineData("oui")]
        [InlineData("d'accord")]
        [InlineData("je sais pas")]
        [InlineData("dormir ?")]
        [InlineData("c'est quoi dormir ?")]
        [InlineData("le chat va dormir dans son panier maintenant")] // 6 mots ou plus : c'est un texte, pas un mot
        public void Pas_un_mot_recorrige(string message)
        {
            var avant = Avant(new[] { Demande, Texte1, Texte2, Texte3 }, NouvelleVersionDuTexte.MessagesDeLaDemandePourUnMot);
            Assert.False(NouvelleVersionDuTexte.MotRecorrige(message, avant));
        }

        [Theory]
        [InlineData("dormir")]
        [InlineData("Dormir.")]
        [InlineData("panier")]
        [InlineData("après")]
        [InlineData("il va dormir")]
        public void Mot_recorrige(string message)
        {
            var avant = Avant(new[] { Demande, Texte1, Texte2, Texte3 }, NouvelleVersionDuTexte.MessagesDeLaDemandePourUnMot);
            Assert.True(NouvelleVersionDuTexte.MotRecorrige(message, avant));
        }

        [Fact]
        public void Mot_sans_demande_de_correction_ni_texte_juste_avant()
        {
            // Sans la demande : rien (ReponseCourte s'en occupe comme avant).
            Assert.False(NouvelleVersionDuTexte.MotRecorrige(Mot, new string?[] { Texte3 }));
            // Le dernier message n'est pas un texte (question du prof suivie d'une réponse courte) : rien.
            Assert.False(NouvelleVersionDuTexte.MotRecorrige(Mot, new string?[] { Demande, Texte3, "oui" }));
            // Cession (#90, #88).
            var avant = Avant(new[] { Demande, Texte1, Texte2, Texte3 }, 6);
            Assert.False(NouvelleVersionDuTexte.MotRecorrige(Mot, avant, exercicesTypeEnJeu: true, copieDejaJugee: false));
            Assert.False(NouvelleVersionDuTexte.MotRecorrige(Mot, avant, exercicesTypeEnJeu: false, copieDejaJugee: true));
        }

        // ------------------------------------------------------------------ le bloc ne part jamais chez l'enfant

        private const string ReponseAvecRelecture =
            "[RELECTURE]\nle → majuscule\nreveil → terminaison du verbe\npâté → il manque une lettre\nil → majuscule\n[/RELECTURE]\n\n"
            + "Bravo, « est » est bien corrigé ! Regarde maintenant le premier mot de ta phrase : il lui manque quelque chose.";

        private const string Visible =
            "Bravo, « est » est bien corrigé ! Regarde maintenant le premier mot de ta phrase : il lui manque quelque chose.";

        [Fact]
        public void Texte_entier_sans_le_bloc()
        {
            Assert.Equal(Visible, RelectureCachee.Retirer(ReponseAvecRelecture));
            Assert.Equal(Visible, ApartesInternes.Retirer(ReponseAvecRelecture)); // texte enregistré, historique, écran rechargé
        }

        [Theory]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        [InlineData(7)]
        [InlineData(500)]
        public void Flux_en_morceaux_sans_le_bloc(int taille)
        {
            var filtre = new ApartesInternes.Filtre(); // le filtre du flux (écran ET voix)
            var sortie = new System.Text.StringBuilder();
            for (var i = 0; i < ReponseAvecRelecture.Length; i += taille)
                sortie.Append(filtre.Passer(ReponseAvecRelecture.Substring(i, Math.Min(taille, ReponseAvecRelecture.Length - i))));
            sortie.Append(filtre.Terminer());
            Assert.Equal(Visible, sortie.ToString());
        }

        [Theory]
        [InlineData("Bravo ! [ARDOISE]\nLe chat dort.\n[/ARDOISE]")]
        [InlineData("[RAPPORT]\ntravaille: rédaction\n[/RAPPORT]")]
        [InlineData("[RELIRE] n'est pas la balise, [RE] non plus.")]
        [InlineData("Regarde [le mot] entre crochets.")]
        [InlineData("[TYPE_DICTEE]")]
        public void Les_autres_balises_passent(string texte)
        {
            Assert.Equal(texte, RelectureCachee.Retirer(texte));
            var filtre = new RelectureCachee.Filtre();
            var sortie = string.Concat(texte.Select(c => filtre.Passer(c.ToString()))) + filtre.Terminer();
            Assert.Equal(texte, sortie);
        }

        [Fact]
        public void Bloc_jamais_ferme_part_tel_quel_plutot_qu_une_reponse_vide()
        {
            const string texte = "[RELECTURE]\nreveil → verbe\nRegarde le mot « reveil ».";
            Assert.Equal(texte, RelectureCachee.Retirer(texte));
        }

        [Fact]
        public void Bloc_en_minuscules_et_ardoise_apres()
        {
            const string texte = "[relecture]\naucune\n[/relecture]\n[ARDOISE]\nLe chat dort.\n[/ARDOISE]";
            Assert.Equal("[ARDOISE]\nLe chat dort.\n[/ARDOISE]", RelectureCachee.Retirer(texte));
        }
    }
}
