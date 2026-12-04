using System.Text;
using SchoolWebApp.Api.Services;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #63 ROUVERT et #126 (retest lot 16, Adam, CP, Maths, Nora, 30/11/2026 20h03). Messages EXACTS du fil
    /// fil-lot16-cp-maths.txt (pièces des signalements #63 et #126).
    /// </summary>
    public class Signalement63Lot16Tests
    {
        private const string Accueil = "[TABLEAU_EFFACE]\n\nSalut Adam !\n\nOn reprend là où on s'était arrêtés.\n\n[ARDOISE]\n79, 80, 81, ...\n[/ARDOISE]\n\nNouveau défi : dis-moi le nombre juste après 85.";
        private const string Apres62 = "Bien sûr, Adam !\n\n[ARDOISE]\n61, 62, 63, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 62.";
        private const string Eleve1 = "Je voudrais faire la suite des nombres, qu'est-ce qui vient après 9 ?";
        private const string Eleve2 = "Je voudrais plutôt faire la suite après 9, qu'est-ce qui vient après 9 ?";

        private const string Sortie1 = "Oui, bravo Adam, c'est bien 81 !\n\nD'accord, on continue la suite des nombres.\n\n[ARDOISE]\n8, 9, 10, ...\n[/ARDOISE]\n\nQu'est-ce qui vient après 9 ?";
        private const string Sortie2 = "Oui, 63, c'est bien ça Adam !\n\nD'accord, on revient à après 9.\n\n[ARDOISE]\n8, 9, 10, ...\n[/ARDOISE]\n\nQu'est-ce qui vient après 9 ?";

        private static string Flux(Func<string?, string> passer, Func<string> terminer, string texte, int taille)
        {
            var sortie = new StringBuilder();
            for (var i = 0; i < texte.Length; i += taille)
                sortie.Append(passer(texte.Substring(i, Math.Min(taille, texte.Length - i))));
            sortie.Append(terminer());
            return sortie.ToString();
        }

        private static string Tableau(string texte, int taille)
        {
            var f = new CalculAuTableau.SuiteSansReponseAuTableau();
            return Flux(f.Passer, f.Terminer, texte, taille);
        }

        private static string Garde(string texte, int taille)
        {
            var g = new DemandeSansBravoGarde();
            return Flux(g.Passer, g.Terminer, texte, taille);
        }

        // ───────── #63 : la question de l'élève est une DEMANDE ─────────

        [Theory]
        [InlineData(Accueil, Eleve1)]
        [InlineData(Apres62, Eleve2)]
        public void Ko63_messages_exacts_sont_des_demandes(string prof, string eleve)
        {
            var v = CalculAuTableau.Juger(new[] { prof }, eleve);
            Assert.NotNull(v);
            Assert.Equal(CalculAuTableau.Jugement.Demande, v!.Jugement);
            Assert.Contains(DemandeSansBravoGarde.MarqueurDuFait, CalculAuTableau.Fait(v));
        }

        [Theory]
        [InlineData("Je voudrais faire la suite après 9.")]
        [InlineData("Je préfère faire la suite après 20.")]
        [InlineData("C'est quoi après 9 ?")]
        [InlineData("Quel nombre vient après 30 ?")]
        [InlineData("Et après 9, on dit quoi ?")]
        public void Autres_questions_et_demandes_d_activite(string eleve)
        {
            var v = CalculAuTableau.Juger(new[] { "[ARDOISE]\n79, 80, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 80." }, eleve);
            Assert.Equal(CalculAuTableau.Jugement.Demande, v?.Jugement);
        }

        [Theory]
        [InlineData("81", CalculAuTableau.Jugement.Juste)]
        [InlineData("Est-ce que c'est 81 ?", CalculAuTableau.Jugement.Juste)]
        [InlineData("C'est 82 ?", CalculAuTableau.Jugement.Faux)]
        [InlineData("Après 80, qu'est-ce qui vient, 81 ?", CalculAuTableau.Jugement.Juste)]
        [InlineData("Qu'est-ce qui vient après 80 ? 81 !", CalculAuTableau.Jugement.Juste)]
        [InlineData("Qu'est-ce qui vient après 80 ? c'est 82", CalculAuTableau.Jugement.Faux)]
        [InlineData("Je veux dire 81", CalculAuTableau.Jugement.Juste)]
        public void Contre_cas_les_vraies_reponses_restent_jugees(string eleve, CalculAuTableau.Jugement attendu)
        {
            var v = CalculAuTableau.Juger(new[] { "[ARDOISE]\n79, 80, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 80." }, eleve);
            Assert.Equal(attendu, v?.Jugement);
        }

        // ───────── CORRIGER Ismail : la réponse dite AVANT la question reste jugée, et le bravo mérité reste ─────────

        private const string Prof80 = "[ARDOISE]\n79, 80, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 80.";

        [Theory]
        [InlineData("81, et après qu'est-ce qui vient ?", CalculAuTableau.Jugement.Juste)]
        [InlineData("C'est 81, et après c'est quoi ?", CalculAuTableau.Jugement.Juste)]
        [InlineData("Je crois que c'est 81 mais c'est quoi après ?", CalculAuTableau.Jugement.Juste)]
        [InlineData("C'est 82, et après c'est quoi ?", CalculAuTableau.Jugement.Faux)]
        [InlineData("Quatre-vingt-un, et après qu'est-ce qui vient ?", CalculAuTableau.Jugement.Juste)]
        public void Ismail_la_reponse_avant_la_question_reste_jugee_et_le_bravo_reste(string eleve, CalculAuTableau.Jugement attendu)
        {
            var v = CalculAuTableau.Juger(new[] { Prof80 }, eleve);
            Assert.Equal(attendu, v?.Jugement);
            var fait = CalculAuTableau.Fait(new[] { Prof80 }, eleve);
            Assert.Null(DemandeSansBravoGarde.Depuis(eleve + "\n\n" + fait));
        }

        [Theory]
        [InlineData("Après 80, qu'est-ce qui vient ?")]
        [InlineData("Et juste après 80, c'est quoi ?")]
        [InlineData("Je voudrais faire la suite après 9, qu'est-ce qui vient après 9 ?")]
        public void Ismail_contre_cas_le_seul_nombre_de_la_question_reste_une_demande(string eleve)
        {
            Assert.Equal(CalculAuTableau.Jugement.Demande, CalculAuTableau.Juger(new[] { Prof80 }, eleve)?.Jugement);
        }

        // ───────── #63 : aucune validation au tour d'une demande (garde de sortie) ─────────

        [Theory]
        [InlineData(1)]
        [InlineData(7)]
        [InlineData(5000)]
        public void Ko63_sorties_exactes_sans_bravo(int taille)
        {
            var s1 = Garde(Sortie1, taille);
            Assert.StartsWith("D'accord, on continue la suite des nombres.", s1);
            Assert.DoesNotContain("bravo", s1, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("81", s1);
            Assert.EndsWith("[ARDOISE]\n8, 9, 10, ...\n[/ARDOISE]\n\nQu'est-ce qui vient après 9 ?", s1);

            var s2 = Garde(Sortie2, taille);
            Assert.StartsWith("D'accord, on revient à après 9.", s2);
            Assert.DoesNotContain("63", s2);
        }

        [Theory]
        [InlineData("D'accord Adam, on y revient tout de suite !\n\n[ARDOISE]\n79, 80, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 80.")]
        [InlineData("Bien sûr, Adam !\n\n[ARDOISE]\n61, 62, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 62.")]
        [InlineData("Oui ! On fait la suite des nombres. C'est bien de vouloir compter, bravo !")]
        public void Contre_cas_une_acceptation_part_telle_quelle(string texte)
        {
            foreach (var taille in new[] { 1, 7, 5000 }) Assert.Equal(texte, Garde(texte, taille));
        }

        [Fact]
        public void Garde_eteinte_sans_le_fait_de_demande()
        {
            Assert.Null(DemandeSansBravoGarde.Depuis(null));
            Assert.Null(DemandeSansBravoGarde.Depuis("81\n\n[Vérifié par l'application : la question posée était « quel nombre vient juste après 80 »…]"));
            var fait = CalculAuTableau.Fait(new[] { Apres62 }, Eleve2);
            Assert.NotNull(DemandeSansBravoGarde.Depuis(Eleve2 + "\n\n" + fait));
        }

        // ───────── #126 : le tableau ne montre pas la réponse ─────────

        [Theory]
        [InlineData("[ARDOISE]\n79, 80, 81, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 80.", "79, 80, ...")]
        [InlineData("Avec plaisir, Adam !\n\n[ARDOISE]\n44, 45, 46, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 45.", "44, 45, ...")]
        [InlineData(Apres62, "61, 62, ...")]
        [InlineData("D'accord, on continue la suite des nombres.\n\n[ARDOISE]\n8, 9, 10, ...\n[/ARDOISE]\n\nQu'est-ce qui vient après 9 ?", "8, 9, ...")]
        [InlineData("[ARDOISE]\n78, 79, 80, 81, 82…\n[/ARDOISE]\nEt après 80 ?", "78, 79, 80, …")]
        public void Ko126_la_reponse_sort_du_tableau(string texte, string tableau)
        {
            foreach (var taille in new[] { 1, 7, 5000 })
            {
                var s = Tableau(texte, taille);
                Assert.Contains("[ARDOISE]\n" + tableau + "\n[/ARDOISE]", s);
                Assert.Equal(texte[texte.IndexOf("[/ARDOISE]", StringComparison.Ordinal)..], s[s.IndexOf("[/ARDOISE]", StringComparison.Ordinal)..]);
            }
        }

        [Theory]
        [InlineData("Oui, bravo Adam, c'est bien 10 !\n\n[ARDOISE]\n9, 10, 11, ...\n[/ARDOISE]\n\nEt après 11, qu'est-ce qui vient ?")]
        [InlineData(Accueil)]
        [InlineData("[ARDOISE]\n79, 80, 81\n[/ARDOISE]\n\nDis-moi le nombre juste après 80.")]
        [InlineData("[ARDOISE]\n79, 80, 81, ...\n[/ARDOISE]\n\nQu'est-ce qui vient juste avant 80 ?")]
        [InlineData("[ARDOISE]\n8 + 3 = ?\n[/ARDOISE]\n\nCombien ça fait ?")]
        [InlineData("Compte avec moi : 1, 2, 3... jusqu'à 10 !")]
        [InlineData("[ARDOISE]\n10, 20, 30, ...\n[/ARDOISE]\n\nQu'est-ce qui vient après 20 ?")]
        public void Contre_cas_le_tableau_ne_change_pas(string texte)
        {
            foreach (var taille in new[] { 1, 7, 5000 }) Assert.Equal(texte, Tableau(texte, taille));
        }

        [Fact]
        public void Ko126_apres_la_coupe_le_juge_relit_une_seule_question()
        {
            var brut = "D'accord Adam, on y revient tout de suite !\n\n[ARDOISE]\n79, 80, 81, ...\n[/ARDOISE]\n\nDis-moi le nombre juste après 80.";
            Assert.Null(CalculAuTableau.Juger(new[] { brut }, "81"));
            var coupe = Tableau(brut, 5000);
            Assert.Equal(CalculAuTableau.Jugement.Juste, CalculAuTableau.Juger(new[] { coupe }, "81")?.Jugement);
            Assert.Equal(CalculAuTableau.Jugement.Faux, CalculAuTableau.Juger(new[] { coupe }, "82")?.Jugement);
        }
    }
}
