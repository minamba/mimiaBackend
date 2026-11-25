using System.Reflection;
using SchoolWebApp.Api.Builders.impl;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #74 (Adam, 23/11/2026, brevet blanc, Maths, Pythagore) — Nora affirme des choses fausses sur
    /// le travail passé de l'élève. Ces tests portent sur les FAITS que le code donne au professeur (aucun appel au
    /// modèle) :
    /// 1. une notion déjà travaillée en préparation, jugée « en cours » par le professeur mais sans mesure de
    ///    maîtrise, ne lui est plus présentée comme « JAMAIS TRAVAILLÉE » (accueil de la 6e séance : « on ne l'a pas
    ///    encore travaillé ensemble » ; conclusion : « pas encore pu être vu ») ;
    /// 2. le mot de la séance précédente lui est rendu comme les mots d'une séance passée ;
    /// 3. une séance de préparation où l'élève n'a rien écrit reçoit au tour de conclusion un fait qui le dit ;
    /// 4. (commentaire CE1) le dernier contenu du tableau est rendu mot pour mot à l'arrivée.
    /// Les méthodes privées du builder sont appelées par réflexion (elles sont statiques et pures).
    /// </summary>
    public class Signalement74MemoireDuProfesseurTests
    {
        // Les données exactes du testeur : une seule notion au programme, travaillée en préparation, jugée « en
        // cours » par Nora (60 % à l'écran), aucune ligne de maîtrise (« a-decouvrir » mesuré).
        private static readonly DateTime Le23Novembre = new(2026, 11, 23, 11, 40, 0, DateTimeKind.Utc);

        private static NotionControle PythagoreTravailleSansMesure() => new()
        {
            Id = 1,
            Libelle = "Le théorème de Pythagore",
            EtatMesure = "a-decouvrir",
            Etat = "en-cours",
            Pourcent = 60,
            TravailleeLe = Le23Novembre.AddMinutes(-60),
            EtatProfesseur = PretControle.NotionEnCours,
            EtatProfesseurLe = Le23Novembre,
        };

        private static NotionControle JamaisVue(string libelle = "Le théorème de Thalès") => new()
        {
            Id = 2,
            Libelle = libelle,
            EtatMesure = "a-decouvrir",
            Etat = "a-decouvrir",
            Pourcent = 0,
        };

        private static PreparationControle Preparation(params NotionControle[] notions) => new()
        {
            Pourcent = 60,
            PerimetreConnu = true,
            Total = notions.Length,
            Notions = notions.ToList(),
        };

        private static string Appeler(string methode, params object?[] arguments)
        {
            var m = typeof(ChatViewModelBuilder).GetMethod(methode, BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new InvalidOperationException($"Méthode {methode} introuvable");
            return (string)m.Invoke(null, arguments)!;
        }

        // ---------- 1. Travaillée sans mesure ≠ jamais travaillée ----------

        [Fact]
        public void Notion_travaillee_et_jugee_sans_mesure_n_est_pas_jamais_travaillee()
        {
            var n = PythagoreTravailleSansMesure();

            Assert.False(EtatNotionPourLeProfesseur.JamaisTravaillee(n));
            Assert.True(EtatNotionPourLeProfesseur.TravailleeSansMesure(n));
            Assert.Equal("déjà travaillée ensemble, pas encore mesurée — tu l'avais jugée en cours le 23/11",
                EtatNotionPourLeProfesseur.Libelle(n));
            Assert.Equal("Le théorème de Pythagore (tu l'avais jugée en cours le 23/11)",
                EtatNotionPourLeProfesseur.AvecJugement(n));
        }

        [Theory]
        [InlineData(true, false, false)]   // travaillée en préparation seulement
        [InlineData(false, true, false)]   // jugée par le professeur seulement
        [InlineData(false, false, true)]   // copie corrigée seulement
        public void Une_seule_trace_de_travail_suffit(bool travaillee, bool jugee, bool copie)
        {
            var n = JamaisVue();
            if (travaillee) n.TravailleeLe = Le23Novembre;
            if (jugee) { n.EtatProfesseur = PretControle.NotionFragile; n.EtatProfesseurLe = Le23Novembre; }
            if (copie) n.Resultat = "reussie";

            Assert.False(EtatNotionPourLeProfesseur.JamaisTravaillee(n));
            Assert.StartsWith("déjà travaillée ensemble, pas encore mesurée", EtatNotionPourLeProfesseur.Libelle(n));
        }

        [Fact]
        public void Sans_aucune_trace_elle_reste_jamais_travaillee()
        {
            var n = JamaisVue();

            Assert.True(EtatNotionPourLeProfesseur.JamaisTravaillee(n));
            Assert.False(EtatNotionPourLeProfesseur.TravailleeSansMesure(n));
            Assert.Equal("jamais travaillée avec toi", EtatNotionPourLeProfesseur.Libelle(n));
            Assert.Equal("Le théorème de Thalès", EtatNotionPourLeProfesseur.AvecJugement(n));
        }

        [Theory]
        [InlineData("acquise", "tenue")]
        [InlineData("a-confirmer", "à confirmer")]
        [InlineData("en-cours", "en cours")]
        [InlineData("fragile", "fragile")]
        public void Une_notion_mesuree_garde_l_etat_mesure_meme_jugee_autrement(string mesure, string attendu)
        {
            // La mesure reste la source de l'état dit au professeur : son jugement « tenue » ne fait pas passer
            // une notion mesurée fragile pour consolidée (règle de ProgrammePourVerdict, inchangée).
            var n = PythagoreTravailleSansMesure();
            n.EtatMesure = mesure;
            n.EtatProfesseur = PretControle.NotionTenue;

            Assert.Equal(attendu, EtatNotionPourLeProfesseur.Libelle(n));
            Assert.False(EtatNotionPourLeProfesseur.TravailleeSansMesure(n));
        }

        [Fact]
        public void Le_programme_du_verdict_ne_dit_plus_jamais_travaillee_pour_la_notion_du_testeur()
        {
            var texte = Appeler("ProgrammePourVerdict", Preparation(PythagoreTravailleSansMesure(), JamaisVue()));

            Assert.Contains("- Le théorème de Pythagore : déjà travaillée ensemble, pas encore mesurée — tu l'avais "
                + "jugée en cours le 23/11 (60 %)", texte);
            Assert.Contains("- Le théorème de Thalès : jamais travaillée avec toi (0 %)", texte);
            Assert.DoesNotContain("Pythagore : jamais", texte);
        }

        [Fact]
        public void Les_faits_d_arrivee_du_controle_rangent_la_notion_dans_deja_travaillees()
        {
            var controle = new ControleScolaireEleve
            {
                Id = 9, MatiereId = 1, MatiereLibelle = "Mathématiques", Sujet = "brevet blanc",
                DateControle = new DateTime(2026, 12, 10),
            };

            var texte = Appeler("MarqueurControle", controle, 17,
                Preparation(PythagoreTravailleSansMesure(), JamaisVue()),
                new DateTime(2026, 11, 23, 12, 44, 0), 1, null);

            Assert.Contains("DÉJÀ TRAVAILLÉES ENSEMBLE EN PRÉPARATION, PAS ENCORE MESURÉES (à reprendre là où vous en "
                + "étiez, pas à présenter comme nouvelles) : « Le théorème de Pythagore (tu l'avais jugée en cours "
                + "le 23/11) ».", texte);
            Assert.Contains("JAMAIS TRAVAILLÉES AVEC TOI (à enseigner, pas à réviser) : « Le théorème de Thalès ».", texte);

            var jamais = texte[texte.IndexOf("JAMAIS TRAVAILLÉES AVEC TOI", StringComparison.Ordinal)..];
            Assert.DoesNotContain("Pythagore", jamais[..jamais.IndexOf('.')]);
        }

        [Fact]
        public void Une_notion_reellement_jamais_vue_reste_seule_dans_la_liste_jamais()
        {
            var controle = new ControleScolaireEleve { Id = 9, MatiereLibelle = "Mathématiques", DateControle = new DateTime(2026, 12, 10) };

            var texte = Appeler("MarqueurControle", controle, 17, Preparation(JamaisVue()),
                new DateTime(2026, 11, 23, 12, 44, 0), 0, null);

            Assert.DoesNotContain("DÉJÀ TRAVAILLÉES ENSEMBLE", texte);
            Assert.Contains("JAMAIS TRAVAILLÉES AVEC TOI (à enseigner, pas à réviser) : « Le théorème de Thalès ».", texte);
        }

        [Fact]
        public void Le_programme_d_une_epreuve_compte_la_notion_jugee_parmi_les_vues()
        {
            var jugee = PythagoreTravailleSansMesure();
            jugee.TravailleeLe = null;   // épreuve : pas de TravailleeLe, seulement le jugement
            jugee.Domaine = "Géométrie";
            var jamais = JamaisVue();
            jamais.Domaine = "Géométrie";

            var texte = Appeler("ProgrammeEpreuvePourVerdict", Preparation(jugee, jamais));

            Assert.Contains("- Le théorème de Pythagore : déjà travaillée ensemble, pas encore mesurée", texte);
            Assert.Contains("- jamais travaillées avec toi : 1 (Le théorème de Thalès)", texte);
        }

        // ---------- 2. Le mot précédent est daté comme passé ----------

        private static PreparationControle AvecVerdict(DateTime pretLe, DateTime? ouverture)
        {
            var p = Preparation(PythagoreTravailleSansMesure());
            p.PretStatut = PretControle.StatutPasPret;
            p.PretLe = pretLe;
            p.DernierePreparationLe = ouverture;
            p.PretObservation = "La restitution de la formule est acquise aujourd'hui.";
            return p;
        }

        [Fact]
        public void A_l_arrivee_le_mot_precedent_est_dit_d_une_seance_passee()
        {
            var texte = Appeler("VerdictPrecedent", AvecVerdict(Le23Novembre, Le23Novembre.AddMinutes(-5)), true);

            Assert.Contains("Tu lui avais dit ce jour-là : « La restitution de la formule est acquise aujourd'hui. » — "
                + "ce sont tes mots d'une séance passée : ne les redis pas comme s'ils parlaient d'aujourd'hui.", texte);
        }

        [Fact]
        public void En_conclusion_un_verdict_de_cette_seance_n_est_pas_dit_passe()
        {
            // Fin imminente puis fin : le verdict a été posé APRÈS l'ouverture de cette préparation.
            var texte = Appeler("VerdictPrecedent", AvecVerdict(Le23Novembre, Le23Novembre.AddMinutes(-5)), false);

            Assert.Contains("Tu lui avais dit : « La restitution de la formule est acquise aujourd'hui. »", texte);
            Assert.DoesNotContain("séance passée", texte);
        }

        [Fact]
        public void En_conclusion_un_verdict_d_avant_l_ouverture_est_dit_passe()
        {
            var texte = Appeler("VerdictPrecedent", AvecVerdict(Le23Novembre, Le23Novembre.AddMinutes(10)), false);

            Assert.Contains("ce sont tes mots d'une séance passée", texte);
        }

        [Fact]
        public void En_conclusion_ouverture_inconnue_phrase_d_avant()
        {
            var texte = Appeler("VerdictPrecedent", AvecVerdict(Le23Novembre, null), false);

            Assert.Contains("Tu lui avais dit : « La restitution", texte);
            Assert.DoesNotContain("séance passée", texte);
        }

        // ---------- 3. Séance de préparation sans une réponse ----------

        [Fact]
        public void Seance_d_une_minute_sans_reponse_le_fait_le_dit()
        {
            // Séance « Test · 1 minute » : ouverte à 11h50 (UTC), accueil du professeur, temps écoulé ; le dernier
            // message de l'élève date de la séance d'avant (11h49).
            var ouverture = new DateTime(2026, 11, 23, 11, 50, 0, DateTimeKind.Utc);
            var messages = new (string?, DateTime)[]
            {
                ("user", ouverture.AddMinutes(-1)),
                ("assistant", ouverture.AddSeconds(5)),
            };

            Assert.False(VerdictsDuTour.EnfantARepondu(false, false, ouverture, messages));

            var fait = VerdictsDuTour.FaitSeanceSansReponse;
            Assert.Contains("N'A ENCORE RIEN ÉCRIT NI DIT", fait);
            Assert.Contains("Ne lui attribue AUCUNE réponse ni AUCUNE réussite d'aujourd'hui", fait);
            Assert.Contains("N'écris ni [RAPPORT], ni [FICHE], ni [CONTROLE_PRET]", fait);
        }

        [Fact]
        public void Une_seule_reponse_dans_la_seance_et_le_verdict_reste_demande()
        {
            var ouverture = new DateTime(2026, 11, 23, 11, 50, 0, DateTimeKind.Utc);
            var messages = new (string?, DateTime)[] { ("user", ouverture.AddSeconds(30)) };

            Assert.True(VerdictsDuTour.EnfantARepondu(false, false, ouverture, messages));
        }

        // ---------- 4. Le tableau d'avant, mot pour mot (commentaire CE1) ----------

        [Fact]
        public void Le_probleme_de_la_veille_est_rendu_avec_ses_vrais_nombres()
        {
            var fil = new (string?, string?)[]
            {
                ("assistant", "Voici ton problème.\n[ARDOISE]\nLina a 2 paquets de 3 bonbons.\nCombien de bonbons a-t-elle ?\n[/ARDOISE]\nLis-le bien."),
                ("user", "6"),
                ("assistant", "Bravo ! [RAPPORT]…[/RAPPORT][FIN_SEANCE]"),
                ("assistant", "[TABLEAU_EFFACE]"),
            };

            var contenu = TableauPrecedent.DernierContenu(fil);

            Assert.Equal("Lina a 2 paquets de 3 bonbons.\nCombien de bonbons a-t-elle ?", contenu);
            var phrase = TableauPrecedent.CeQuiYEtait(contenu);
            Assert.Contains("MOT POUR MOT", phrase);
            Assert.Contains("« Lina a 2 paquets de 3 bonbons.", phrase);
            Assert.Contains("reprends CES valeurs exactement", phrase);
        }

        [Fact]
        public void Le_dernier_bloc_gagne_et_l_eleve_ne_compte_pas()
        {
            var fil = new (string?, string?)[]
            {
                ("assistant", "[ARDOISE]12 + 5[/ARDOISE] puis [ARDOISE]23 + 15[/ARDOISE]"),
                ("user", "[ARDOISE]faux[/ARDOISE]"),
                ("assistant", "[ARDOISE]   [/ARDOISE] Bien."),
            };

            Assert.Equal("23 + 15", TableauPrecedent.DernierContenu(fil));
        }

        [Fact]
        public void Sans_tableau_dans_l_historique_la_phrase_d_avant_est_gardee_a_l_identique()
        {
            Assert.Null(TableauPrecedent.DernierContenu(new (string?, string?)[] { ("assistant", "Bonjour !"), ("user", "salut") }));
            Assert.Equal("Ce que tu y avais écrit la dernière fois, tu t'en souviens ; lui ne le voit plus.",
                TableauPrecedent.CeQuiYEtait(null));
        }

        [Fact]
        public void Un_tableau_trop_long_est_coupe()
        {
            var long_ = new string('x', TableauPrecedent.LongueurMax + 50);
            var contenu = TableauPrecedent.DernierContenu(new (string?, string?)[] { ("assistant", $"[ARDOISE]{long_}[/ARDOISE]") });

            Assert.EndsWith(" […]", contenu);
            Assert.Equal(TableauPrecedent.LongueurMax + 4, contenu!.Length);
        }
    }
}
