using SchoolWebApp.Api.Services;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// #89 KO lot 9 v2 — CORRIGER d'Omar (30/11/2026) : <see cref="TexteFideleAuTableau"/> remplaçait à tort des tableaux
    /// LÉGITIMES : (a) le modèle à recopier écrit par le PROF (« Le chat mange des croquettes. », fil du lot 7 et f88b), puis
    /// remontré après la copie fautive ; (b) la version juste montrée APRÈS la tentative (« montre-moi la bonne version »,
    /// bilan « Voici ton texte corrigé : ») devenait le texte FAUTIF de l'élève. Messages élève copiés des fils, sans retouche.
    /// </summary>
    public class Signalement89KoLot9V2Tests
    {
        // Fil du lot 7 (revues/bug-89-ko-lot7/fil-lot7-f89.txt) et retest du lot 5 (f88b).
        private const string DemandeCopieLot7 = "On verra la dictée après. Écris-moi une petite phrase au tableau, je vais la recopier.";
        private const string DemandeCopieF88b = "J'ai déjà corrigé rue tout à l'heure. Maintenant écris-moi une petite phrase au tableau, je vais la recopier.";
        private const string ModeleProf = "Pas de souci, on la reprend après.\n\nJe te l'écris au tableau pour que tu la recopies.\n\n[ARDOISE]\nLe chat mange des croquettes.\n[/ARDOISE]\n\nVas-y, recopie-la.";
        private const string CopieFautive = "le chat mange des croquette";

        private const string Demande = "On laisse la dictée. Je voudrais écrire la suite d'une petite histoire sur un chat, je l'écris et tu m'aides à corriger.";
        private const string Texte1 = "le chat se reveil et il mange sa pâté. il et content";
        private const string Texte2 = "Je continue l'histoire : le chat se reveil et il mange sa pâté. il est content";
        private const string Juste = "Le chat se réveille et il mange sa pâtée. Il est content.";

        /// <summary>Le filtre tel que le builder le construit : <paramref name="fil"/> = (prof ?, contenu), le message du tour en dernier.</summary>
        private static TexteFideleAuTableau? FiltreDuTour((bool Prof, string Contenu)[] fil, bool garde = false)
        {
            var eleve = fil.Where(m => !m.Prof).Select(m => (string?)m.Contenu).ToList();
            var debut = TexteFideleAuTableau.DebutDuFiltre(eleve);
            if (debut < 0) return null;
            var historique = fil.Take(fil.Length - 1).Select(m => (m.Prof, (string?)m.Contenu));
            return new TexteFideleAuTableau(eleve.Skip(debut), eleve.Take(debut), garde, TexteFideleAuTableau.ModelesDuProf(historique));
        }

        private static string Flux(TexteFideleAuTableau f, string reponse, int taille)
        {
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < reponse.Length; i += taille) sb.Append(f.Passer(reponse.Substring(i, Math.Min(taille, reponse.Length - i))));
            return sb.Append(f.Terminer()).ToString();
        }

        [Fact]
        public void Copie_f88b_le_modele_du_prof_n_est_jamais_retire_meme_avec_la_copie_fautive_d_une_seance_d_avant()
        {
            // Séance d'avant (Adam rejoue) : modèle, copie fautive ; puis la demande f88b, qui contient « corrigé ».
            var fil = new[] { (false, DemandeCopieLot7), (true, ModeleProf), (false, CopieFautive), (false, DemandeCopieF88b) };
            Assert.Null(FiltreDuTour(fil)); // le prof est la source : aucun filtre

            // Même sans la demande de copie dans la fenêtre, le modèle écrit AVANT la copie reste intact.
            var f = new TexteFideleAuTableau([Demande], [CopieFautive], false,
                TexteFideleAuTableau.ModelesDuProf([(false, DemandeCopieLot7), (true, ModeleProf), (false, CopieFautive)]));
            Assert.Equal(ModeleProf, Flux(f, ModeleProf, 3));
            Assert.Equal(ModeleProf, f.Corriger(ModeleProf));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(5000)]
        public void Copie_le_modele_remontre_apres_sa_copie_fautive_n_est_pas_remplace_par_sa_copie(int taille)
        {
            // Il a demandé de l'aide pour corriger SA copie : le modèle remontré pour comparer reste celui du prof.
            var fil = new[]
            {
                (false, DemandeCopieLot7), (true, ModeleProf), (false, CopieFautive),
                (true, "Compare avec le tableau."), (false, "tu m'aides à corriger ?"),
            };
            var f = FiltreDuTour(fil);
            Assert.NotNull(f);
            var reponse = "Regarde bien le modèle :\n[ARDOISE]Le chat mange des croquettes.[/ARDOISE]\nQu'est-ce qui change à la fin de « croquette » ?";
            var sortie = Flux(f!, reponse, taille);
            Assert.Equal(reponse, sortie);
            Assert.DoesNotContain(CopieFautive, sortie);
        }

        [Fact]
        public void Pollution_la_version_propre_ecrite_APRES_son_texte_n_est_pas_un_modele()
        {
            // Séance d'avant du lot 7 : son texte, puis la version propre du prof. Ce n'est pas un modèle.
            var modeles = TexteFideleAuTableau.ModelesDuProf([(false, Demande), (false, Texte1), (true, "Je corrige ton histoire."),
                (false, Texte2), (true, Juste + "\n\nBien corrigé, tout est juste cette fois !")]);
            Assert.Empty(modeles);
        }

        [Theory]
        [InlineData("Montre-moi la bonne version, s'il te plaît.")]
        [InlineData("je n'y arrive pas")]
        [InlineData("Tu peux me donner la correction ?")]
        public void Bonne_version_demandee_apres_deux_essais_la_ligne_juste_passe(string demandeVersion)
        {
            var fil = new[] { (false, Demande), (false, Texte1), (true, "Il reste des fautes."), (false, Texte2), (true, "Regarde encore."), (false, demandeVersion) };
            Assert.Null(FiltreDuTour(fil));
        }

        [Fact]
        public void Bonne_version_demandee_SANS_essai_le_filtre_reste()
        {
            Assert.NotNull(FiltreDuTour([(false, Demande + " Montre-moi la bonne version.")]));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(4)]
        [InlineData(5000)]
        public void Bilan_voici_ton_texte_corrige_son_texte_fautif_n_est_jamais_presente_comme_la_version_corrigee(int taille)
        {
            var fil = new[] { (false, Demande), (false, Texte1), (true, "Il reste des fautes."), (false, Texte2) };
            var f = FiltreDuTour(fil, garde: true);
            Assert.NotNull(f);
            var reponse = "Bravo pour ton travail !\nVoici ton texte corrigé :\n[ARDOISE]" + Juste + "[/ARDOISE]\nOn continue ?";
            var flux = Flux(f!, reponse, taille);
            foreach (var sortie in new[] { flux, f!.Corriger(reponse) })
            {
                Assert.DoesNotContain("reveil", sortie);   // son texte fautif ne passe pas pour la correction
                Assert.DoesNotContain("pâtée", sortie);    // la version juste non plus (non demandée)
                Assert.DoesNotContain("[ARDOISE]", sortie);
                Assert.Contains("On continue ?", sortie);
            }
        }

        [Fact]
        public void Citation_sous_une_annonce_de_correction_est_retiree_pas_remplacee()
        {
            var f = FiltreDuTour([(false, Demande), (false, Texte1), (true, "…"), (false, Texte2)])!;
            var sortie = f.Corriger("La bonne version, c'est « " + Juste + " » Tu vois ?");
            Assert.DoesNotContain("reveil", sortie);
            Assert.DoesNotContain("pâtée", sortie);
        }

        [Theory]
        [InlineData(1)]
        [InlineData(3)]
        [InlineData(5000)]
        public void Flux_combine_ApartesInternes_puis_TexteFidele_relecture_jetee_tableau_fidele_verdict_remplace(int taille)
        {
            // Ordre du builder : ApartesInternes.Filtre ([RELECTURE] #89 v2, puis balises mal écrites #113, apartés),
            // …, ReponseNonDonnee, puis TexteFideleAuTableau en DERNIER.
            var fil = new[] { (false, Demande), (false, Texte1), (true, "Il reste des fautes."), (false, Texte2) };
            var fidele = FiltreDuTour(fil, garde: true)!;
            var apartes = new ApartesInternes.Filtre();
            var brut = "[RELECTURE]\nreveil → se réveille\npâté → pâtée\n[/RELECTURE]\nPas de souci, on continue ton histoire !\n[ARDOISE]"
                + Juste + "[/ARDOISE]\nElle est bien corrigée. Qu'est-ce que le chat fait après avoir mangé ?";
            var sb = new System.Text.StringBuilder();
            for (var i = 0; i < brut.Length; i += taille) sb.Append(fidele.Passer(apartes.Passer(brut.Substring(i, Math.Min(taille, brut.Length - i)))));
            sb.Append(fidele.Passer(apartes.Terminer())).Append(fidele.Terminer());
            var sortie = sb.ToString();

            Assert.DoesNotContain("RELECTURE", sortie);
            Assert.DoesNotContain("se réveille", sortie);
            Assert.DoesNotContain("pâtée", sortie);
            Assert.Contains("[ARDOISE]le chat se reveil et il mange sa pâté. il est content[/ARDOISE]", sortie);
            Assert.Contains(TexteFideleAuTableau.PhraseIlResteDesFautes, sortie);
            Assert.DoesNotContain("bien corrigée", sortie);
        }
    }
}
