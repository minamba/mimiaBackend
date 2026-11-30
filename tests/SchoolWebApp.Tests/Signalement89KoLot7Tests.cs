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

        // ------------------------------------------------------------------ #89 v2 (Omar) : le bloc ne fuit JAMAIS

        /// <summary>Le texte passé au filtre du flux (écran ET voix) en morceaux de la taille donnée.</summary>
        private static string ParLeFlux(string texte, int taille)
        {
            var filtre = new ApartesInternes.Filtre();
            var sortie = new System.Text.StringBuilder();
            for (var i = 0; i < texte.Length; i += taille)
                sortie.Append(filtre.Passer(texte.Substring(i, Math.Min(taille, texte.Length - i))));
            sortie.Append(filtre.Terminer());
            return sortie.ToString();
        }

        /// <summary>Les quatre passages : Retirer (les deux) et le flux en morceaux de 1, 3 et 500.</summary>
        private static IEnumerable<string> PartoutOuIlPasse(string texte)
        {
            yield return RelectureCachee.Retirer(texte);
            yield return ApartesInternes.Retirer(texte);
            foreach (var taille in new[] { 1, 3, 500 }) yield return ParLeFlux(texte, taille);
        }

        // Les formes justes du banc (tours 2, 3, 5) : aucune ne doit sortir.
        private static readonly string[] FormesJustes = ["se réveille", "pâtée", "après", "panier"];

        private static void AucuneFormeJuste(string sortie)
        {
            foreach (var f in FormesJustes) Assert.DoesNotContain(f, sortie);
            Assert.DoesNotContain("RELECTURE", sortie, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void Flux_coupe_au_milieu_du_bloc_rien_du_bloc_et_le_repli_prend_le_relais()
        {
            // Coupure max_tokens au milieu du bloc (1er passage du banc) : ni le bloc ni une bulle vide.
            const string texte = "[RELECTURE]\nreveil → se réveille\npâté → pâtée\naprés → apr";
            foreach (var sortie in PartoutOuIlPasse(texte))
            {
                AucuneFormeJuste(sortie);
                Assert.Equal(RelectureCachee.PhraseDeRepli, sortie);
            }
        }

        [Fact]
        public void Bloc_jamais_ferme_est_jete_plutot_que_montre()
        {
            // Inverse de l'ancien test « Bloc_jamais_ferme_part_tel_quel… ».
            const string texte = "[RELECTURE]\nreveil → se réveille\npâté → pâtée";
            foreach (var sortie in PartoutOuIlPasse(texte))
            {
                AucuneFormeJuste(sortie);
                Assert.Equal(RelectureCachee.PhraseDeRepli, sortie);
            }
        }

        [Fact]
        public void Bloc_non_ferme_suivi_d_une_ligne_vide_puis_de_la_reponse_seule_la_reponse_sort()
        {
            const string texte = "[RELECTURE]\nreveil → se réveille\npâté → pâtée\n\nRegarde bien le verbe de ta première phrase : il lui manque quelque chose.";
            foreach (var sortie in PartoutOuIlPasse(texte))
            {
                AucuneFormeJuste(sortie);
                Assert.Equal("Regarde bien le verbe de ta première phrase : il lui manque quelque chose.", sortie);
            }
        }

        [Fact]
        public void Bloc_de_plus_de_1500_caracteres_aucune_ligne_du_bloc()
        {
            var lignes = string.Concat(Enumerable.Range(0, 60).Select(i => $"mot{i} → aprés devient après, panié devient panier\n"));
            Assert.True(lignes.Length > 1500);
            foreach (var bloc in new[] { "[RELECTURE]\n" + lignes + "[/RELECTURE]\n\nRegarde le premier mot.", "[RELECTURE]\n" + lignes })
            {
                foreach (var sortie in PartoutOuIlPasse(bloc))
                {
                    AucuneFormeJuste(sortie);
                    Assert.DoesNotContain("mot1", sortie);
                    Assert.True(sortie == "Regarde le premier mot." || sortie == RelectureCachee.PhraseDeRepli, sortie);
                }
            }
        }

        [Theory]
        [InlineData("[/RELECTURE]")]
        [InlineData("[/ RELECTURE]")]
        [InlineData("[/RELECTURE ]")]
        [InlineData("[ /relecture ]")]
        [InlineData("[FIN RELECTURE]")]
        [InlineData("[Fin de relecture]")]
        public void Variantes_de_fermeture(string fermeture)
        {
            var texte = "[RELECTURE]\nreveil → se réveille\npâté → pâtée\n" + fermeture + "\nRegarde le verbe de ta phrase.";
            foreach (var sortie in PartoutOuIlPasse(texte))
            {
                AucuneFormeJuste(sortie);
                Assert.Equal("Regarde le verbe de ta phrase.", sortie);
            }
        }

        [Fact]
        public void Repli_seulement_si_rien_de_visible_n_est_sorti()
        {
            // Une phrase avant le bloc non fermé : elle suffit, pas de repli ajouté.
            const string texte = "Je regarde ton texte. [RELECTURE]\npâté → pâtée";
            foreach (var sortie in PartoutOuIlPasse(texte))
            {
                AucuneFormeJuste(sortie);
                Assert.DoesNotContain(RelectureCachee.PhraseDeRepli, sortie);
                Assert.StartsWith("Je regarde ton texte.", sortie);
            }
        }

        [Fact]
        public void Mot_du_texte_recopie_tel_quel_en_reponse_a_une_question_n_est_pas_un_mot_recorrige()
        {
            // 🟡 d'Omar : « Quel est le verbe ? » → « chat » (mauvaise réponse) ne doit pas recevoir le rappel du mot réécrit
            // (« s'il est juste, dis-lui que c'est juste ») mais celui de la réponse courte.
            var avant = new List<string> { Demande, Texte1, Texte2 };
            Assert.Null(RappelDuTour("chat", avant));
            Assert.True(ReponseCourte.Concerne("chat", "Très bien ! Dans ta phrase « le chat se reveil », quel est le verbe ?"));
            // Le mot vraiment réécrit reste reconnu.
            Assert.Equal(NouvelleVersionDuTexte.RappelMotRecorrige, RappelDuTour("réveille", avant));
        }

        [Fact]
        public void Consigne_du_bloc_limitee_a_5_lignes_et_fermeture_rappelee()
        {
            Assert.Contains("5 lignes AU PLUS", NouvelleVersionDuTexte.RelireAvantDeParler);
            Assert.Contains("Ferme TOUJOURS le bloc par " + RelectureCachee.Fermeture, NouvelleVersionDuTexte.RelireAvantDeParler);
        }

        [Fact]
        public void Bloc_en_minuscules_et_ardoise_apres()
        {
            const string texte = "[relecture]\naucune\n[/relecture]\n[ARDOISE]\nLe chat dort.\n[/ARDOISE]";
            Assert.Equal("[ARDOISE]\nLe chat dort.\n[/ARDOISE]", RelectureCachee.Retirer(texte));
        }
    }
}
