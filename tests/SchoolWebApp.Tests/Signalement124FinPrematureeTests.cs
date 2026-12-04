using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// Signalement #124 (Adam, CE1, lot 16) : Adrien clôt la séance (adieux + [FICHE] + [RAPPORT] + [FIN_SEANCE]) avec 302 s
    /// puis 614 s au compteur. Garantie du code en sortie : la conclusion est remplacée par une relance.
    /// </summary>
    public class Signalement124FinPrematureeTests
    {
        // Message EXACT (fil-lot16-ce1-lecture1.txt, 18:22:31), élève « noir », secondesRestantes 302.
        private const string Cas1 =
            "Bien lu, « noir » !\n\nOn arrête ici pour aujourd'hui, Adam. Tu as bien lu l'histoire de Léa et son chat, bravo !\n\n"
            + "À bientôt !\n\n[FICHE]\nnotion: Lire à voix haute un texte court d'un seul tenant\ndomaine: Lecture\netat: en cours\n"
            + "contenu:\nLire à voix haute, c'est dire les mots écrits sans les transformer, phrase après phrase.\n\n## La méthode\n"
            + "1. Je regarde la phrase entière avant de commencer.\n[/FICHE]\n\n[RAPPORT]\ntravaille: lecture à voix haute du texte "
            + "« Le chat de Léa »\ncomprehension: 15\nrevision: non évalué\nremarque: Test Adam a bien lu la première phrase et le mot "
            + "« noir ». Il a eu besoin d'aide pour repérer le prénom Léa dans le texte.\na_revoir: Repérer un nom propre dans un texte\n"
            + "[/RAPPORT]\n\n[FIN_SEANCE]";

        // Cas 2 (rapport d'Adam, 19h31) : élève « un prénom », secondesRestantes 614.
        private const string Cas2 =
            "Bravo, Minou a un prénom, Adam ! On s'arrête là pour aujourd'hui, Adam… À bientôt !\n\n[RAPPORT]\nremarque: ok\n[/RAPPORT]\n\n[FIN_SEANCE]";

        // Déclencheur réel : parole de l'élève + faits du tour (qui contiennent « arrête », « au revoir »…).
        private static string Declencheur(string eleve) =>
            eleve + "\n\n" + PromptsPedagogiques.MarqueurTempsDuTour(302, "cycle2", 7, false)
            + "\n\n" + PromptsPedagogiques.RegleDesReponsesFausses
            + "\n\n[Fait : s'il dit au revoir, tu t'arrêtes.]";

        private static string Passer(FinPrematureeGarde.Filtre f, string texte, int taille)
        {
            var sortie = new System.Text.StringBuilder();
            for (var i = 0; i < texte.Length; i += taille)
                sortie.Append(f.Passer(texte.Substring(i, Math.Min(taille, texte.Length - i))));
            return sortie.Append(f.Terminer()).ToString();
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Ko124_cas1_message_exact_remplace(int taille)
        {
            var f = FinPrematureeGarde.Depuis(Declencheur("noir"), 302, TypeAccueil.Aucun);
            Assert.NotNull(f);
            var sortie = Passer(f!, Cas1, taille);
            Assert.Equal("Bien lu, « noir » !\n\n" + FinPrematureeGarde.Relance, sortie);
            Assert.True(f!.Remplacee);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Ko124_cas2_remplace(int taille)
        {
            var f = FinPrematureeGarde.Depuis(Declencheur("un prénom"), 614, TypeAccueil.Aucun)!;
            var sortie = Passer(f, Cas2, taille);
            Assert.Equal("Bravo, Minou a un prénom, Adam ! " + FinPrematureeGarde.Relance, sortie);
            Assert.DoesNotContain("bientôt", sortie);
            Assert.DoesNotContain("[FIN_SEANCE]", sortie);
            Assert.DoesNotContain("[RAPPORT]", sortie);
        }

        [Fact]
        public void Balise_seule_sans_adieux_est_remplacee()
        {
            var f = FinPrematureeGarde.Depuis("noir", 302, TypeAccueil.Aucun)!;
            Assert.Equal("Bien lu !\n" + FinPrematureeGarde.Relance, Passer(f, "Bien lu !\n[FIN_SEANCE]", 3));
        }

        // Corpus (revues/corpus/messages-prof-balises.json, espagnol 3e) : adieux EN ESPAGNOL + bloc d'archive avant le bilan.
        private const string Espagnol =
            "[ES]Hasta la próxima, Adam. ¡Buen trabajo hoy con el pretérito indefinido![/ES]\n\n[COMPREHENSION_ORALE]\nlangue: es\n"
            + "passage:\nCuando era niño, iba a la playa todos los veranos.\nreponse:\nIl n'a pas répondu.\n[/COMPREHENSION_ORALE]\n\n"
            + "[RAPPORT]\nremarque: ok\n[/RAPPORT]\n\n[FIN_SEANCE]";

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Corpus_espagnol_adieux_retires_archive_gardee(int taille)
        {
            var f = FinPrematureeGarde.Depuis("Pedro olvidó su mochila.", 600, TypeAccueil.Aucun)!;
            var sortie = Passer(f, Espagnol, taille);
            Assert.DoesNotContain("Hasta", sortie);
            Assert.DoesNotContain("[RAPPORT]", sortie);
            Assert.DoesNotContain("[FIN_SEANCE]", sortie);
            Assert.StartsWith("[COMPREHENSION_ORALE]\nlangue: es", sortie);
            Assert.Contains("[/COMPREHENSION_ORALE]\n\n" + FinPrematureeGarde.Relance, sortie);
        }

        [Theory]
        [InlineData("Repeat after me: [EN]See you later![/EN] Your turn!")]
        [InlineData("Répète : [ES]¡Hasta luego![/ES] À toi !")]
        public void Vocabulaire_d_adieu_sans_fin_de_seance_rien_ne_change(string texte)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
                Assert.Equal(texte, Passer(FinPrematureeGarde.Depuis("ok", 600, TypeAccueil.Aucun)!, texte, taille));
        }

        [Theory]
        [InlineData(60)]
        [InlineData(120)]
        [InlineData(null)]
        public void Temps_presque_ecoule_pas_de_garde(int? secondes) =>
            Assert.Null(FinPrematureeGarde.Depuis("noir", secondes, TypeAccueil.Aucun));

        [Theory]
        [InlineData("Au revoir !")]
        [InlineData("je dois partir")]
        [InlineData("on peut arrêter ?")]
        [InlineData("j'ai fini")]
        public void Eleve_qui_part_pas_de_garde(string eleve) =>
            Assert.Null(FinPrematureeGarde.Depuis(Declencheur(eleve), 302, TypeAccueil.Aucun));

        [Fact]
        public void Les_faits_du_tour_ne_comptent_pas_comme_une_demande_d_arret() =>
            Assert.NotNull(FinPrematureeGarde.Depuis(Declencheur("noir"), 302, TypeAccueil.Aucun));

        [Theory]
        [InlineData(TypeAccueil.FinProche)]
        [InlineData(TypeAccueil.Retour)]
        public void Accueil_pas_de_garde(TypeAccueil accueil) =>
            Assert.Null(FinPrematureeGarde.Depuis("noir", 302, accueil));

        [Theory]
        [InlineData("Le programme pour aujourd'hui : les syllabes. Lis-moi « pa » ?")]
        [InlineData("Bravo ! On arrête cet exercice et on passe aux mots. Lis-moi « chat ».")]
        [InlineData("Bien.\n[FICHE]\nnotion: x\n[/FICHE]\nOn continue ?")]
        [InlineData("Tu as tout juste, c'est fini pour ce texte ! On en lit un autre ?")]
        public void Sans_fin_de_seance_rien_ne_change(string texte)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
            {
                var f = FinPrematureeGarde.Depuis("noir", 302, TypeAccueil.Aucun)!;
                Assert.Equal(texte, Passer(f, texte, taille));
                Assert.False(f.Remplacee);
            }
        }
    }
}
