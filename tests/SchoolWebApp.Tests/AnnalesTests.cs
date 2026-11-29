using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.AnnalesExamens;
using SchoolWebApp.Dal.Stockage;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LES ANNALES (29/11/2026) : la page officielle des sujets lue sans modèle, le rattachement vérifié, la même
    /// épreuve d'une année sur l'autre, le dossier créé tout seul et jamais touché par la purge des cours, la fiche
    /// donnée au professeur.
    /// </summary>
    public class AnnalesTests
    {
        // Extrait de la vraie page 2026 (forme conservée) : copie de l'Internet Archive, liens préfixés par /web/….
        private const string Page = """
            <h2>Sommaire</h2>
            <h2>Les sujets du diplôme national du brevet</h2>
            <h3>Métropole, La Réunion, Mayotte</h3>
            <a href="/web/20261106043107/https://www.education.gouv.fr/sites/default/files/document/diplome-national-du-brevet-2026-sciences-serie-generale-518603.pdf">Diplôme national du brevet 2026 : Sciences (série générale)</a>
            <a href="/web/20261106043107/https://www.education.gouv.fr/sites/default/files/document/diplome-national-du-brevet-2026-sciences-serie-generale-518633.pdf">Diplôme national du brevet 2026 : Sciences (série générale)</a>
            <a href="/web/20261106043107/https://www.education.gouv.fr/sites/default/files/document/diplome-national-du-brevet-2026-francais-dictee-amenagee-serie-generale-518399.pdf">Dictée aménagée</a>
            <a href="/sites/default/files/document/cap-2026-francais-518000.pdf">CAP 2026 : français</a>
            <h3>Antilles et Guyane</h3>
            <a href="/web/20261106043107/https://www.education.gouv.fr/sites/default/files/document/diplome-national-du-brevet-2026-mathematiques-serie-generale-518657.pdf">Mathématiques (série générale)</a>
            <h2>Les sujets du baccalauréat général, technologique et professionnel</h2>
            <h3>Philosophie</h3>
            <h4>M&eacute;tropole, La R&eacute;union, Mayotte</h4>
            <a href="https://www.education.gouv.fr/sites/default/files/document/bac-2026-philosophie-voie-generale-519000.pdf">Philosophie (voie générale)</a>
            <a href="https://exemple.fr/ailleurs.pdf">Hors du site</a>
            """;

        [Fact]
        public void La_page_rend_ses_pdf_avec_leur_zone_et_leur_groupe()
        {
            var liens = PageAnnales.Liens(Page);

            Assert.Equal(6, liens.Count); // le lien hors du site est écarté
            Assert.All(liens, l => Assert.StartsWith("https://www.education.gouv.fr/sites/default/files/document/", l.Url));
            Assert.Equal("Métropole, La Réunion, Mayotte", liens[0].Zone);
            Assert.Equal("Les sujets du diplôme national du brevet", liens[0].Groupe);
            Assert.Equal("Philosophie", liens[^1].Groupe);
        }

        [Fact]
        public void Seuls_les_sujets_de_metropole_sans_amenagement_ni_cap_sont_candidats()
        {
            var candidats = PageAnnales.Candidats(PageAnnales.Liens(Page)).Select(l => l.NomFichier).ToList();

            Assert.Equal(
                [
                    "diplome-national-du-brevet-2026-sciences-serie-generale-518603.pdf",
                    // Le sujet de MATHS, rangé sous « Sciences » par la page : il reste candidat, l'en-tête tranchera.
                    "diplome-national-du-brevet-2026-sciences-serie-generale-518633.pdf",
                    "bac-2026-philosophie-voie-generale-519000.pdf",
                ],
                candidats);
        }

        [Fact]
        public void La_derniere_copie_de_la_page_sans_parametre_est_retenue()
        {
            const string json = """
                [["timestamp","original","statuscode"],
                ["20250614070814","https://www.education.gouv.fr/brevet-bac-et-cap-les-sujets-des-examens-2026-504911","200"],
                ["20261106043107","https://www.education.gouv.fr/brevet-bac-et-cap-les-sujets-des-examens-2026-504911","200"],
                ["20261201000000","https://www.education.gouv.fr/brevet-bac-et-cap-les-sujets-des-examens-2026-504911?fbclid=x","200"]]
                """;

            var copie = PageAnnales.DerniereCopie(json);

            Assert.NotNull(copie);
            Assert.Equal("20261106043107", copie.Value.Horodatage);
            Assert.EndsWith("examens-2026-504911", copie.Value.Url);
            Assert.Null(PageAnnales.DerniereCopie("[]"));
            Assert.Null(PageAnnales.DerniereCopie("pas du json"));
        }

        [Fact]
        public void Le_rattachement_ne_garde_que_nos_epreuves_et_les_pdf_fournis_une_seule_fois()
        {
            const string reponse = """
                Voici : {"rattachements":[
                  {"epreuve":"DNB_2027_MATHS","documents":[2]},
                  {"epreuve":"DNB_2027_SCIENCES","documents":[1,2,99]},
                  {"epreuve":"INCONNUE","documents":[3]},
                  {"epreuve":"dnb_2027_francais","documents":[3,4,5,6,7]}
                ]}
                """;

            var r = AnnalesService.AnalyserRattachement(
                reponse, ["DNB_2027_MATHS", "DNB_2027_SCIENCES", "DNB_2027_FRANCAIS"], [1, 2, 3, 4, 5, 6, 7]);

            Assert.NotNull(r);
            Assert.Equal(3, r.Count);
            Assert.Equal([2], r.Single(x => x.Code == "DNB_2027_MATHS").Ids);
            Assert.Equal([1], r.Single(x => x.Code == "DNB_2027_SCIENCES").Ids); // le 2 est déjà pris, le 99 inconnu
            Assert.Equal(Annales.DocumentsMax, r.Single(x => x.Code == "DNB_2027_FRANCAIS").Ids.Count);
            Assert.Null(AnnalesService.AnalyserRattachement("rien", ["X"], [1]));
        }

        [Theory]
        [InlineData("DNB_2027_MATHS", "DNB_MATHS")]
        [InlineData("dnb_2028_maths", "DNB_MATHS")]
        [InlineData("BAC_GENERAL_2027_SVT", "BAC_GENERAL_SVT")]
        [InlineData("BACFR_G_2027_FRANCAIS", "BACFR_G_FRANCAIS")]
        public void La_meme_epreuve_garde_sa_cle_d_une_session_a_l_autre(string code, string cle)
        {
            Assert.Equal(cle, Annales.CleStable(code));
        }

        [Theory]
        [InlineData("DNB_2027", "Brevet", "Brevet")]
        [InlineData("BAC_GENERAL_2027", "Bac", "Bac général")]
        [InlineData("BAC_STMG_2027", "Bac", "Bac STMG")]
        [InlineData("BAC_STI2D_2027", "Bac", "Bac STI2D")]
        [InlineData("BAC_PRO_2027", "Bac pro", "Bac pro")]
        [InlineData("BACFR_G_2027", "Bac de français et de maths", "Bac de français et de maths (1re générale)")]
        [InlineData("BACFR_T_2027", "Bac de français et de maths", "Bac de français et de maths (1re technologique)")]
        public void Le_diplome_se_lit_dans_le_code_de_l_examen(string code, string libelle, string attendu)
        {
            Assert.Equal(attendu, Annales.Diplome(code, libelle));
        }

        [Theory]
        [InlineData(2026, 11, 29, 2026)]
        [InlineData(2027, 1, 10, 2026)]
        [InlineData(2027, 6, 30, 2026)]
        [InlineData(2027, 7, 1, 2027)]
        public void L_annee_cherchee_est_celle_de_juin_dernier(int a, int m, int j, int attendue)
        {
            Assert.Equal(attendue, Annales.AnneeCible(new DateTime(a, m, j)));
        }

        [Fact]
        public void Un_pdf_se_reconnait_a_ses_premiers_octets()
        {
            Assert.True(AnnalesService.EstUnPdf("%PDF-1.7 …"u8.ToArray()));
            Assert.False(AnnalesService.EstUnPdf("<!DOCTYPE html>"u8.ToArray()));
        }

        [Fact]
        public void Le_dossier_des_annales_se_cree_tout_seul_et_la_purge_des_cours_ne_le_voit_pas()
        {
            var racine = Path.Combine(Path.GetTempPath(), "mimia-annales-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(racine);
            try
            {
                var configuration = new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?> { ["Stockage:CoursControles"] = racine })
                    .Build();

                var annales = new StockageAnnalesDisque(configuration, NullLogger<StockageAnnalesDisque>.Instance);

                // Sans la marque du disque : rien n'est écrit.
                Assert.False(annales.Preparer());
                Assert.False(Directory.Exists(Path.Combine(racine, "annales")));

                File.WriteAllText(Path.Combine(racine, StockagePlanchesDisque.Marque), string.Empty);
                Assert.True(annales.Preparer());
                Assert.True(Directory.Exists(Path.Combine(racine, "annales")));

                var chemin = annales.EcrireAsync(2026, "%PDF-1.7"u8.ToArray(), "sujet.pdf").GetAwaiter().GetResult();
                Assert.StartsWith("2026", chemin);
                Directory.SetCreationTimeUtc(Path.Combine(racine, "annales"), DateTime.UtcNow.AddDays(-30));
                Directory.SetCreationTimeUtc(Path.Combine(racine, "annales", "2026"), DateTime.UtcNow.AddDays(-30));

                // La purge des cours de contrôle ne connaît que des dossiers d'élèves NUMÉRIQUES.
                var cours = new StockageCoursControlesDisque(configuration, NullLogger<StockageCoursControlesDisque>.Instance);
                Assert.Empty(cours.DossiersAnciens());

                annales.Supprimer(chemin);
                Assert.False(Directory.Exists(Path.Combine(racine, "annales", "2026")));
                Assert.True(Directory.Exists(Path.Combine(racine, "annales")));
            }
            finally
            {
                Directory.Delete(racine, recursive: true);
            }
        }

        [Fact]
        public void Le_professeur_recoit_la_fiche_et_les_regles_des_exercices_type()
        {
            var texte = AgentPedagogiqueService.ContexteAnnale(new FichesAnnalesSeance.FicheDeSeance(
                new FicheAnnale(7, 2026, "DNB_2027_MATHS", "## Déroulé\nPartie 1…"), "Brevet", "Brevet de mathématiques"));

            Assert.Contains("EXERCICES TYPE BREVET", texte);
            Assert.Contains("PRÊT dans cette matière pour son examen blanc", texte);
            Assert.Contains("PROPOSE-LUI en une question des exercices type brevet (« Brevet de mathématiques »)", texte);
            Assert.Contains("sujet officiel de 2026", texte);
            Assert.Contains("TES PROPRES exercices", texte);
            Assert.Contains("JAMAIS le sujet officiel", texte);
            Assert.Contains("[DEMANDE_DOCUMENT]", texte);
            Assert.Contains("SUR SON CAHIER", texte);
            Assert.Contains("IL LE FAIT SEUL, COMME À L'EXAMEN", texte);
            Assert.Contains("tu ne lui poses AUCUNE question dessus", texte);
            Assert.Contains("jamais la réponse ni la méthode complète", texte);
            Assert.Contains("## Déroulé", texte);

            // La préparation de l'épreuve officielle : même fiche, autre phrase d'entrée.
            var officielle = AgentPedagogiqueService.ContexteAnnale(new FichesAnnalesSeance.FicheDeSeance(
                new FicheAnnale(7, 2026, "DNB_2027_MATHS", "## Déroulé"), "Brevet", "Brevet de mathématiques", ExamenBlanc: false));
            Assert.Contains("PRÊT pour cette épreuve", officielle);
            Assert.DoesNotContain("examen blanc", officielle);
        }

        [Fact]
        public void A_l_arrivee_la_proposition_est_un_fait_qui_passe_avant_les_revisions()
        {
            var fait = SchoolWebApp.Api.Builders.impl.ChatViewModelBuilder.PropositionExercicesType(new FichesAnnalesSeance.FicheDeSeance(
                new FicheAnnale(4, 2026, "DNB_2027_MATHS", "## Déroulé"), "Brevet", "Brevet de mathématiques"));

            Assert.StartsWith("[IL EST PRÊT POUR SON EXAMEN BLANC DANS CETTE MATIÈRE", fait);
            Assert.Contains("AVANT de reprendre les révisions", fait);
            Assert.Contains("EXERCICES TYPE BREVET (« Brevet de mathématiques »)", fait);
            Assert.Contains("attends sa réponse", fait);
            Assert.Contains("aucune question pour le guider", fait);
            Assert.Contains("[DEMANDE_DOCUMENT]", fait);
        }

        [Fact]
        public void Signalement_90_une_reponse_tapee_a_un_exercice_type_n_est_ni_validee_ni_reprise_au_bilan()
        {
            // Au tour : plus le « si c'est juste, dis-le franchement : oui, c'est ça » du rappel ordinaire.
            var rappel = SchoolWebApp.Api.Services.ReponseChiffree.RappelExerciceType;
            Assert.Contains("NI juste NI faux", rappel);
            Assert.Contains("[DEMANDE_DOCUMENT]", rappel);
            Assert.DoesNotContain("dis-le franchement", rappel);

            // Au bilan (mot du professeur au parent) : seule une photo corrigée prouve un exercice type.
            var bilan = SchoolWebApp.Api.Builders.impl.ChatViewModelBuilder.BilanExercicesType;
            Assert.Contains("PHOTO de son cahier", bilan);
            Assert.Contains("Une réponse TAPÉE ne prouve rien", bilan);
            Assert.Contains("« traité sans aide »", bilan);
            Assert.Contains("si elle était fausse, dis-le", bilan);
        }

        [Fact]
        public void Signalement_90_le_mode_exercices_type_ne_part_que_si_un_exercice_type_a_ete_pose()
        {
            Assert.False(SchoolWebApp.Api.Builders.impl.ChatViewModelBuilder.ExerciceTypePose(
                new[] { "On reprend les fractions : combien font 3/4 + 1/4 ?", null }));
            Assert.True(SchoolWebApp.Api.Builders.impl.ChatViewModelBuilder.ExerciceTypePose(
                new[] { "Exercice 1 (4 points)… Fais-le sur ton cahier et envoie-moi la photo." }));
            Assert.True(SchoolWebApp.Api.Builders.impl.ChatViewModelBuilder.ExerciceTypePose(
                new[] { "Voici l'énoncé. [DEMANDE_DOCUMENT]" }));
        }

        [Fact]
        public void La_consigne_de_la_fiche_porte_la_definition_officielle_et_interdit_de_recopier()
        {
            var consigne = AnnalesService.ConsigneFiche(2026, new EpreuvePourAnnale(
                "DNB_2027_MATHS", "Brevet de mathématiques", "Brevet", 2027, "2 h · coefficient 2", "Pas de QCM."));

            Assert.Contains("sujet officiel de 2026", consigne);
            Assert.Contains("Brevet 2027 — Brevet de mathématiques : 2 h · coefficient 2 Pas de QCM.", consigne);
            Assert.Contains("Ne recopie AUCUN énoncé", consigne);
            Assert.Contains("c'est la définition officielle qui l'emporte", consigne);
        }

        // ------------------------------------------------------------------ #92 : les fiches coupées
        // Les fins RÉELLES relevées par Adam le 29/11 (GET /admin/annales), précédées d'un début de fiche plausible.

        private const string Debut = "## 1. Déroulé\n- Durée : 2 h, 50 points.\n\n## 2. Parties\nTrois exercices indépendants.\n\n";
        private const string DebutAvecGabarit = Debut + "## 3. Barème\nRépartition indiquée.\n\n## 4. Pièges\nUnités oubliées.\n\n## 5. Gabarit\n";

        [Theory]
        // DNB_2027_HG_EMC : 890 caractères, coupée dès la partie 1.
        [InlineData(Debut + "Épreuve d'histoire-géographie-EMC (2 h, noté /40, ramené /20) : 3 exercices — analyse de documents (15 pts), développement construit (18 pts), croquis/schéma/fr")]
        // BAC_GENERAL_2027_PHYSIQUE_CHIMIE : coupée au milieu d'un gabarit, bloc ``` ouvert.
        [InlineData(DebutAvecGabarit + "```\nQ8. Comparer à des courbes de simulation fournies.\n```\n\n### Gabarit « cinétique / synthèse »\n```\nContexte : [synthèse d'")]
        // BAC_GENERAL_2027_ARTS_PLASTIQUES : coupée au milieu d'un mot, sans bloc ni crochet ouvert.
        [InlineData(DebutAvecGabarit + "[document 1] à [document 5] documents en annexe\n(œuvres d'époques / techniques différentes).\n\nConsigne : à partir d'au moins deux œuvres du cor")]
        // BAC_PRO_2027_ECO_GESTION : finit sur le titre « ## 4 », parties 4 et 5 absentes.
        [InlineData(Debut + "## 3. Barème\nRSE (piliers social/sociétal/environnemental), chiffres clés d'un modèle économique.\n\n## 4")]
        public void Les_quatre_fiches_coupees_du_signalement_92_sont_reperees(string fiche)
        {
            Assert.NotNull(Annales.FicheCoupee(fiche));
            Assert.NotNull(AnnalesService.RaisonDeCoupure("end_turn", fiche));
        }

        [Theory]
        // DNB_2027_MATHS : la fiche complète du même relevé.
        [InlineData(DebutAvecGabarit + "> 3. Déterminer/Calculer [grandeur], en détaillant la démarche.\n> 4. [Question de synthèse mobilisant les résultats précédents].")]
        [InlineData(DebutAvecGabarit + "```\nContexte : [situation]\nQ1. [question]\n```")]
        [InlineData(DebutAvecGabarit + "- [situation]\n- Calculatrice autorisée")]
        [InlineData(DebutAvecGabarit + "| Partie | Points |\n|---|---|\n| 1 | 20 |")]
        [InlineData(DebutAvecGabarit + "Consigne : [consigne de l'exercice]\r\n\r\n")]
        public void Une_fiche_complete_n_est_pas_signalee(string fiche)
        {
            Assert.Null(Annales.FicheCoupee(fiche));
            Assert.Null(AnnalesService.RaisonDeCoupure("end_turn", fiche));
            Assert.Null(AnnalesService.RaisonDeCoupure(null, fiche));
        }

        [Theory]
        [InlineData("max_tokens")]
        [InlineData("refusal")]
        [InlineData("pause_turn")]
        public void Une_reponse_arretee_avant_sa_fin_est_coupee_meme_si_le_texte_parait_complet(string arret)
        {
            var complete = DebutAvecGabarit + "Consigne : [consigne de l'exercice].";
            Assert.Null(Annales.FicheCoupee(complete));
            Assert.NotNull(AnnalesService.RaisonDeCoupure(arret, complete));
        }

        [Fact]
        public void Une_fiche_vide_n_est_pas_dite_coupee()
        {
            Assert.Null(Annales.FicheCoupee(null));
            Assert.Null(Annales.FicheCoupee("  "));
        }
    }
}
