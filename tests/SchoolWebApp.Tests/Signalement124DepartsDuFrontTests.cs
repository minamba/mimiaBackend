using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Prompts;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #124, CORRIGER d'Ismail : (1) la garde laisse passer la clôture quand l'élève a écrit une phrase de départ que le
    /// front accepte (liste DEPARTS d'ardoise.js, recopiée dans <see cref="DepartsDeLEleve"/>) ; (2) un bloc de langue
    /// ouvert avant la conclusion est refermé avant la relance ; (3) un mot d'adieu dans un bloc d'archive ne coupe pas le
    /// bloc ; (5) « arrêt » n'importe où éteint la garde (accepté, prudent).
    /// </summary>
    public class Signalement124DepartsDuFrontTests
    {
        private static string Declencheur(string eleve) =>
            eleve + "\n\n" + PromptsPedagogiques.MarqueurTempsDuTour(302, "cycle2", 7, false)
            + "\n\n" + PromptsPedagogiques.RegleDesReponsesFausses;

        private static string Passer(FinPrematureeGarde.Filtre f, string texte, int taille)
        {
            var sortie = new System.Text.StringBuilder();
            for (var i = 0; i < texte.Length; i += taille)
                sortie.Append(f.Passer(texte.Substring(i, Math.Min(taille, texte.Length - i))));
            return sortie.Append(f.Terminer()).ToString();
        }

        // (1) Une phrase par motif de DEPARTS (front), avec les formes citées par Ismail.
        [Theory]
        [InlineData("je suis fatigué")]
        [InlineData("Je suis crevé")]
        [InlineData("j'en ai marre")]
        [InlineData("J’en ai marre")]
        [InlineData("je pars")]
        [InlineData("je m'en vais")]
        [InlineData("je dois y aller")]
        [InlineData("je quitte")]
        [InlineData("merci beaucoup")]
        [InlineData("merci pour tout")]
        [InlineData("on continue demain")]
        [InlineData("on se voit la prochaine fois")]
        [InlineData("c'est bon pour aujourd'hui")]
        [InlineData("c'est bon pour moi")]
        [InlineData("j'ai terminé")]
        [InlineData("j'ai assez")]
        [InlineData("j'arrête")]
        [InlineData("je veux quitter")]
        [InlineData("quitter le cours")]
        [InlineData("à demain")]
        [InlineData("bye")]
        [InlineData("salut")]
        [InlineData("bonne soirée")]
        [InlineData("bon week-end")]
        [InlineData("bon dimanche")]
        [InlineData("bonnes vacances")]
        [InlineData("stop")]
        public void Depart_accepte_par_le_front_eteint_la_garde(string eleve)
        {
            Assert.True(DepartsDeLEleve.DemandeArret(eleve));
            Assert.Null(FinPrematureeGarde.Depuis(Declencheur(eleve), 302, TypeAccueil.Aucun));
        }

        // Contre-cas du front lui-même : « je vais arrêter DE me tromper » n'est pas un départ.
        [Theory]
        [InlineData("noir")]
        [InlineData("je vais quitter de vue le chat")]
        [InlineData("je suis content")]
        [InlineData("merci")]
        public void Pas_un_depart(string eleve) => Assert.False(DepartsDeLEleve.DemandeArret(eleve));

        // (5) Accepté (prudent) : « arrêt » n'importe où, même dans une phrase lue, éteint la garde (motif d'origine).
        [Fact]
        public void Arret_dans_une_phrase_lue_eteint_la_garde_accepte() =>
            Assert.Null(FinPrematureeGarde.Depuis(Declencheur("Le chat s'arrête"), 302, TypeAccueil.Aucun));

        // (2) Cas exact d'Ismail : le bloc [ES] ouvert avant la conclusion se ferme avant la relance française.
        private const string LangueOuverte =
            "[ES]¡Muy bien, Adam! Has trabajado mucho hoy. ¡Hasta pronto![/ES]\n\n[RAPPORT]\nremarque: ok\n[/RAPPORT]\n\n[FIN_SEANCE]";

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Bloc_de_langue_ouvert_est_referme_avant_la_relance(int taille)
        {
            var f = FinPrematureeGarde.Depuis("muy bien", 302, TypeAccueil.Aucun)!;
            var sortie = Passer(f, LangueOuverte, taille);
            Assert.True(f.Remplacee);
            Assert.Equal("[ES]¡Muy bien, Adam! Has trabajado mucho hoy. [/ES]\n\n" + FinPrematureeGarde.Relance, sortie);
            Assert.DoesNotContain("Hasta pronto", sortie);
            Assert.DoesNotContain("[RAPPORT]", sortie);
        }

        [Fact]
        public void Bloc_ferme_dans_le_retenu_lui_meme_rien_a_refermer() =>
            Assert.Equal(string.Empty, FinPrematureeGarde.FermeturesManquantes("Bien ! ", "[ES]¡Adiós![/ES]\n[FIN_SEANCE]"));

        [Fact]
        public void Bloc_deja_ferme_dans_le_texte_parti_rien_a_refermer() =>
            Assert.Equal(string.Empty, FinPrematureeGarde.FermeturesManquantes("[ES]Bien[/ES] ", "¡Adiós! [/ES][FIN_SEANCE]"));

        // (3) Mot d'adieu DANS un bloc d'archive : le bloc part entier, rien n'est retenu ni remplacé.
        private const string ArchiveAvecAdieu =
            "Muy bien.\n\n[COMPREHENSION_ORALE]\nlangue: es\npassage:\nAna dijo adiós a su madre. Hasta luego, mamá.\n"
            + "reponse:\nAna dit au revoir à sa maman.\n[/COMPREHENSION_ORALE]\n\nOn continue : lis la phrase suivante ?";

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Adieu_dans_un_bloc_d_archive_ne_coupe_pas_le_bloc(int taille)
        {
            var g = FinPrematureeGarde.Depuis("noir", 302, TypeAccueil.Aucun)!;
            // Morceau par morceau, le bloc part au fil de l'eau (rien n'est retenu jusqu'à la fin du message).
            var avantFin = new System.Text.StringBuilder();
            for (var i = 0; i < ArchiveAvecAdieu.Length; i += taille)
                avantFin.Append(g.Passer(ArchiveAvecAdieu.Substring(i, Math.Min(taille, ArchiveAvecAdieu.Length - i))));
            Assert.Contains("[/COMPREHENSION_ORALE]", avantFin.ToString());
            Assert.Equal(ArchiveAvecAdieu, avantFin.Append(g.Terminer()).ToString());
            Assert.False(g.Remplacee);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(5000)]
        public void Adieu_dans_un_bloc_d_archive_puis_vraie_cloture_le_bloc_reste_entier(int taille)
        {
            var g = FinPrematureeGarde.Depuis("noir", 302, TypeAccueil.Aucun)!;
            var texte = ArchiveAvecAdieu.Replace("On continue : lis la phrase suivante ?", "À bientôt !\n[FIN_SEANCE]");
            var sortie = Passer(g, texte, taille);
            Assert.True(g.Remplacee);
            Assert.Contains("passage:\nAna dijo adiós a su madre. Hasta luego, mamá.\n", sortie);
            Assert.Contains("[/COMPREHENSION_ORALE]", sortie);
            Assert.DoesNotContain("À bientôt", sortie);
            Assert.EndsWith(FinPrematureeGarde.Relance, sortie);
        }

        [Fact]
        public void Hors_blocs_d_archive_porte_le_bloc_d_un_segment_au_suivant()
        {
            string? ouvert = null;
            Assert.Equal("Bien. ", FinPrematureeGarde.HorsBlocsDArchive("Bien. [COMPREHENSION_ORALE]Ana dijo adiós.", ref ouvert));
            Assert.Equal("COMPREHENSION_ORALE", ouvert);
            Assert.Equal(" À toi ?", FinPrematureeGarde.HorsBlocsDArchive("Hasta luego.[/COMPREHENSION_ORALE] À toi ?", ref ouvert));
            Assert.Null(ouvert);
            // Un bloc de langue n'est pas une archive : son texte compte.
            Assert.Equal("[ES]¡Hasta pronto![/ES]", FinPrematureeGarde.HorsBlocsDArchive("[ES]¡Hasta pronto![/ES]", ref ouvert));
        }
    }
}
