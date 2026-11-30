using SchoolWebApp.Api.Builders.impl;
using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #121 (Adam, 30/11/2026, CE1, élève 26, conversation 58, lot 15) : dictée au clavier « dos. pot. nid. »,
    /// copie « do pot ni ». Question à côté (« c'est quoi un dossier ? »), « dos » → « Bien joué, « dos » est corrigé !
    /// Erreur n°2… », « nid » → « Bien joué, « nid » est corrigé ! Il reste l'erreur n°1 : tu as écrit « do » pour
    /// « dos »… Tu me réécris « dos » ? ». Cause : dictée corrigée dans la séance (pas de numéro en base) → aucun fait
    /// « déjà corrigés », et les lettres muettes calculées sur le seul message « nid » disaient « dos » PAS juste.
    /// Fil exact : pièce 432 du signalement (fil-lot15-dictee.txt).
    /// </summary>
    public class Signalement121DicteeDejaCorrigeTests
    {
        private const string Dicte = "dos. pot. nid.";
        private const string Copie = "do pot ni";

        private const string Copie1700 = "do pot ni\n[DICTÉE AU CLAVIER : cette copie est celle que l’élève vient de rendre, "
            + "tapée au clavier — tu l’as sous les yeux. Ne lui demande JAMAIS de photo : il n’a pas de cahier, il n’y a rien "
            + "à photographier. Une fois les deux textes au tableau, tu reprends les erreurs DANS L’ORDRE DES NUMÉROS, en "
            + "commençant par le 1.]";

        private const string Tableau1700 = "[ARDOISE]\nLa dictée\ndos. pot. nid.\n\nTa copie\ndo pot ni\n[/ARDOISE]\n\n"
            + "Erreur n°1 : tu as écrit « do » pour « dos ». Il manque la lettre « s » à la fin, muette, comme dans "
            + "« dossier ». Tu me réécris « dos » ?";

        private const string Reponse1701 = "On reste sur ta dictée.\n\nUn dossier, c'est comme un petit classeur pour ranger "
            + "des papiers. On y revient si tu veux !\n\nErreur n°1 : tu as écrit « do » pour « dos ». Il manque la lettre "
            + "« s » à la fin, muette. Tu me réécris « dos » ?";

        private const string Prof1703 = "Bien joué, « dos » est corrigé !\n\nErreur n°2 : tu as écrit « ni » pour « nid ». "
            + "Il manque la lettre « d » à la fin, muette. Tu me réécris « nid » ?";

        /// <summary>Le fil de la séance tel que l'historique le donne, du début de la séance (dictée 12 reprise, « riz ») au tour visé.</summary>
        private static List<(string? Role, string? Contenu)> Fil(bool avecQuestionACote = true, bool jusquA1703 = true)
        {
            var fil = new List<(string? Role, string? Contenu)>
            {
                ("assistant", "[TABLEAU_EFFACE]\n\n\n[DICTEE_AU_TABLEAU]12[/DICTEE_AU_TABLEAU]\nBonjour Test Adam, content de te revoir !\n\n"
                    + "[ARDOISE]\nLa dictée\nriz. lit. pain.\n\nTa copie\nri lit pain\n[/ARDOISE]\n\nErreur n°1 : tu as écrit « ri » "
                    + "pour « riz ». Tu me réécris « riz » ?"),
                ("user", "riz"),
                ("assistant", "Bien joué, « riz » est corrigé !\n\n[DICTEE_CORRIGEE]\ntitre: Dictée de mots riz, lit, pain\n"
                    + "etat: corrigee\n[/DICTEE_CORRIGEE]\n\nBravo Test Adam, ta dictée est toute juste !"),
                ("user", "Je voudrais une nouvelle petite dictée de 3 mots, au clavier."),
                ("assistant", "D'accord pour une nouvelle petite dictée de mots. Tu l'écris sur ton cahier ou au clavier ?\n\n"
                    + "[DICTEE]\ndos.\npot.\nnid.\n[/DICTEE]"),
                ("user", Copie1700),
                ("assistant", Tableau1700),
            };
            if (avecQuestionACote)
            {
                fil.Add(("user", "c'est quoi un dossier ?"));
                fil.Add(("assistant", Reponse1701));
            }
            if (jusquA1703)
            {
                fil.Add(("user", "dos"));
                fil.Add(("assistant", Prof1703));
            }
            return fil;
        }

        // Le tour exact du bug : « nid », après « dos » corrigé.
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Nid_apres_dos_corrige_toute_la_dictee_est_corrigee(bool avecQuestionACote)
        {
            var faits = ChatViewModelBuilder.FaitsDeCorrectionDansLaSeance(Dicte, Copie, true, "nid", Fil(avecQuestionACote));

            Assert.NotNull(faits);
            Assert.Contains("DÉJÀ CORRIGÉS PAR L'ÉLÈVE", faits);
            Assert.Contains("n°1 (« dos »), n°2 (« nid »)", faits);
            Assert.Contains("Il n'en reste aucun", faits);
            // Plus aucun fait de lettres qui dise « dos » faux.
            Assert.DoesNotContain("« dos » : on ne trouve pas", faits);
            Assert.DoesNotContain("« dos » : il a écrit", faits);
            Assert.DoesNotContain("TOUJOURS MAL ÉCRIT", faits);
        }

        // AVANT le correctif, la même entrée donnait « dos » PAS juste (cause du bug, preuve sur le fait de lettres).
        [Fact]
        public void Ancien_calcul_sur_le_seul_message_disait_dos_pas_juste()
        {
            var ancien = ChatViewModelBuilder.FaitsDeCorrectionAuTour(Dicte, Copie, true, "nid");
            Assert.NotNull(ancien);
            Assert.Contains("« dos » : on ne trouve pas ce mot écrit juste", ancien);
        }

        // Le tour « dos » (n°1) : n°1 corrigé, il reste le n°2 ; « nid » reste dit faux, « dos » non.
        [Fact]
        public void Dos_corrige_reste_le_numero_2()
        {
            var faits = ChatViewModelBuilder.FaitsDeCorrectionDansLaSeance(Dicte, Copie, true, "dos", Fil(jusquA1703: false));

            Assert.NotNull(faits);
            Assert.Contains("n°1 (« dos »)", faits);
            Assert.Contains("Reprends au n°2", faits);
            Assert.Contains("« nid »", faits);
            Assert.DoesNotContain("« dos » : on ne trouve pas", faits);
            Assert.DoesNotContain("« pot » : on ne trouve pas", faits);
        }

        // Réécriture FAUSSE du n°2 (« nit ») : n°2 n'est pas corrigé, « dos » toujours pas redemandé.
        [Fact]
        public void Nit_faux_le_numero_2_reste_a_corriger()
        {
            var faits = ChatViewModelBuilder.FaitsDeCorrectionDansLaSeance(Dicte, Copie, true, "nit", Fil());

            Assert.NotNull(faits);
            Assert.Contains("n°1 (« dos »)", faits);
            Assert.DoesNotContain("n°2 (« nid »)", faits);
            Assert.Contains("il reste : n°2", faits);
            Assert.Contains("« nid » : il a écrit « ni »", faits);
            Assert.DoesNotContain("« dos » : on ne trouve pas", faits);
        }

        // Contre-cas : la question à côté ne corrige rien (pas de fait « déjà corrigés », faits de la copie inchangés).
        [Fact]
        public void Question_a_cote_ne_corrige_rien()
        {
            var fil = Fil(avecQuestionACote: false, jusquA1703: false);
            var faits = ChatViewModelBuilder.FaitsDeCorrectionDansLaSeance(Dicte, Copie, true, "c'est quoi un dossier ?", fil);

            Assert.Equal(ChatViewModelBuilder.FaitsDeCorrectionAuTour(Dicte, Copie, true, "c'est quoi un dossier ?"), faits);
            Assert.DoesNotContain("DÉJÀ CORRIGÉS", faits!);
        }

        // Contre-cas : le « riz » de la dictée 12 (avant le [DICTEE] du jour) ne compte pas pour cette dictée.
        [Fact]
        public void Le_fil_part_apres_la_nouvelle_dictee()
        {
            var faits = ChatViewModelBuilder.FaitsDeCorrectionDansLaSeance("riz. dos.", "ri do", true, "dos",
                Fil(avecQuestionACote: false, jusquA1703: false));
            Assert.DoesNotContain("« riz »)", faits ?? string.Empty);
        }

        // Réécriture COMPLÈTE (autant de mots que la dictée) : les lettres restent jugées sur le message (#83 inchangé).
        [Fact]
        public void Reecriture_complete_garde_les_lettres_du_message()
        {
            var faits = ChatViewModelBuilder.FaitsDeCorrectionDansLaSeance(Dicte, Copie, true, "dos pot ni", Fil(jusquA1703: false));
            Assert.NotNull(faits);
            Assert.Contains("« nid » : il a écrit « ni »", faits);
            Assert.Contains("TOUJOURS MAL ÉCRIT (« ni »)", faits);
        }

        [Theory]
        [InlineData("do pot ni", "dos. pot ni")]
        [InlineData("le peti chat", "le petit chat")]
        public void Copie_apres_corrections_remplace_la_forme_fautive(string copie, string attendu)
        {
            var ecarts = EcartsDictee.Calculer(copie == "do pot ni" ? Dicte : "le petit chat", copie)!;
            Assert.Equal(attendu, EcartsDictee.CopieApresCorrections(copie, ecarts.Take(1)));
        }
    }
}
