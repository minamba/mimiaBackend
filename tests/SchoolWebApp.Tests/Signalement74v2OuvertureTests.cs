using System.Reflection;
using SchoolWebApp.Api.Builders.impl;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #74 v2 (contrôle d'Omar sur c02f7cb) — `derniere_preparation_le` FIGÉ.
    ///
    /// En base (lecture VPS du 25/11, conversation 56, contrôle 47) : ouverture 11:38:10, 3 préparations, alors que
    /// les séances 5 à 9 ont eu lieu (11:41, 11:44, 11:47, 11:49, 11:50:22). Cause : « Quitter » puis « Continuer la
    /// préparation » en moins d'une minute est pris pour un rechargement de page, et un rechargement ne rouvre pas la
    /// préparation. L'écran dit maintenant « nouvelle séance » (aucun départ gardé) : `RouvreLaPreparation`.
    ///
    /// Le rejeu prend les messages RÉELS 10404 → 10440 (rôle, date). L'heure de sortie n'est pas enregistrée en base :
    /// elle est posée 30 s avant chaque accueil — n'importe quelle valeur sous la minute donne le même résultat, et
    /// c'est la seule qui reproduise la base (aucune réouverture pendant les séances 5 à 9).
    /// </summary>
    public class Signalement74v2OuvertureTests
    {
        private static DateTime T(string hms) =>
            DateTime.SpecifyKind(DateTime.Parse("2026-11-23 " + hms, System.Globalization.CultureInfo.InvariantCulture),
                DateTimeKind.Utc);

        // Conversation 56, messages 10404 → 10440 (lecture VPS 2026-11-25-1315), rôle et date.
        private static readonly (int Id, string Role, DateTime Date)[] Conversation56 =
        {
            (10404, "assistant", T("11:38:19.9287528")), (10405, "user", T("11:38:40.2985803")),
            (10406, "assistant", T("11:38:41.7756975")), (10407, "user", T("11:39:05.5299556")),
            (10408, "assistant", T("11:39:07.9688759")), (10409, "user", T("11:39:35.2271405")),
            (10410, "assistant", T("11:39:38.1846169")), (10411, "user", T("11:40:08.1001277")),
            (10412, "assistant", T("11:40:09.3734774")),
            (10413, "assistant", T("11:41:30.1513709")), (10414, "user", T("11:41:49.7908985")),
            (10415, "assistant", T("11:41:50.8353163")), (10416, "user", T("11:42:15.0025608")),
            (10417, "assistant", T("11:42:18.0372383")), (10418, "user", T("11:42:45.1715294")),
            (10419, "assistant", T("11:42:51.4974025")), (10420, "assistant", T("11:43:27.1445455")),
            (10421, "assistant", T("11:44:19.1216435")), (10422, "user", T("11:44:40.8441652")),
            (10423, "assistant", T("11:44:42.5298529")), (10424, "user", T("11:45:07.6761855")),
            (10425, "assistant", T("11:45:14.5092605")), (10426, "user", T("11:46:11.3720666")),
            (10427, "assistant", T("11:46:14.0121044")), (10428, "assistant", T("11:46:39.7620816")),
            (10429, "assistant", T("11:47:33.8495563")), (10430, "user", T("11:47:52.1571705")),
            (10431, "assistant", T("11:47:55.2605011")), (10432, "user", T("11:48:19.4214045")),
            (10433, "assistant", T("11:48:26.0546760")), (10434, "assistant", T("11:49:02.4567058")),
            (10435, "assistant", T("11:49:12.8309566")), (10436, "user", T("11:49:31.7641920")),
            (10437, "assistant", T("11:49:34.6774276")), (10438, "assistant", T("11:50:09.0817724")),
            (10439, "assistant", T("11:50:22.7611938")),
            (10440, "assistant", T("11:51:25.1314892")), // « Le temps est écoulé » : conclusion de la séance 9
        };

        // Valeurs de la base après la séance 4 (seule ouverture enregistrée de la fenêtre).
        private static readonly DateTime OuvertureSeance4 = T("11:38:10.4659267");
        private const int PreparationsApresSeance4 = 3;

        // Accueils des séances 5 à 9 (message [TABLEAU_EFFACE]) ; la demande part ~5 s avant le message écrit.
        private static readonly DateTime[] AccueilsSeances5a9 =
            { T("11:41:30.1513709"), T("11:44:19.1216435"), T("11:47:33.8495563"), T("11:49:12.8309566"), T("11:50:22.7611938") };

        private static readonly TimeSpan Generation = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan SortieAvantAccueil = TimeSpan.FromSeconds(30);

        private static readonly DateTime FinSeance9 = T("11:51:25.1314892");
        private static readonly DateTime PretLeEnBase = T("11:51:25.1422247");

        /// <summary>Rejoue les accueils 5 à 9 (+ ceux passés en argument) : ouverture et nombre de préparations.</summary>
        private static (DateTime Ouverture, int Nombre) Rejouer(bool nouvelleSeanceSelonLEcran, params DateTime[] accueilsEnPlus)
        {
            var ouverture = OuvertureSeance4;
            var nombre = PreparationsApresSeance4;

            foreach (var accueil in AccueilsSeances5a9.Concat(accueilsEnPlus))
            {
                var demande = accueil - Generation;
                if (VerdictsDuTour.RouvreLaPreparation(
                        memeSujet: true, TypeAccueil.Retour, absenceApresSortie: SortieAvantAccueil, nouvelleSeanceSelonLEcran))
                {
                    ouverture = demande;
                    nombre++;
                }
            }

            return (ouverture, nombre);
        }

        private static IEnumerable<(string?, DateTime)> MessagesAvant(DateTime instant) =>
            Conversation56.Where(m => m.Date < instant).Select(m => ((string?)m.Role, m.Date));

        private static string VerdictPrecedent(PreparationControle preparation, bool aLArrivee)
        {
            var m = typeof(ChatViewModelBuilder).GetMethod("VerdictPrecedent", BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new InvalidOperationException("VerdictPrecedent introuvable");
            return (string)m.Invoke(null, new object?[] { preparation, aLArrivee })!;
        }

        // ---------- La cause, sur les valeurs de la base ----------

        [Fact]
        public void Sans_le_mot_de_l_ecran_le_rejeu_redonne_la_base_figee()
        {
            // Ancien écran / c02f7cb : 11:38:10 et 3 préparations, exactement les valeurs lues en base.
            var (ouverture, nombre) = Rejouer(nouvelleSeanceSelonLEcran: false);

            Assert.Equal(OuvertureSeance4, ouverture);
            Assert.Equal(PreparationsApresSeance4, nombre);
        }

        [Fact]
        public void Continuer_la_preparation_rouvre_chaque_seance()
        {
            var (ouverture, nombre) = Rejouer(nouvelleSeanceSelonLEcran: true);

            Assert.Equal(AccueilsSeances5a9[^1] - Generation, ouverture);
            Assert.Equal(PreparationsApresSeance4 + 5, nombre);
        }

        // ---------- Séance 9 (« 1 minute », aucun message de l'élève) ----------

        [Fact]
        public void Seance_9_conclusion_recoit_FaitSeanceSansReponse()
        {
            var (ouverture, _) = Rejouer(nouvelleSeanceSelonLEcran: true);

            // Même appel que ChatViewModelBuilder.EnfantARepondu au tour de fin (annonce, pas le tour de l'élève).
            var repondu = VerdictsDuTour.EnfantARepondu(
                tourDArrivee: false, tourDeLEleve: false, ouverture, MessagesAvant(FinSeance9));

            Assert.False(repondu); // → VerdictsDuTour.FaitSeanceSansReponse au lieu de la demande de verdict
        }

        [Fact]
        public void Seance_9_avec_l_ouverture_figee_le_verdict_etait_demande()
        {
            // Le défaut lui-même : 11:38:10 compte les réponses des séances 4 à 8 (10405 … 10436).
            var (ouverture, _) = Rejouer(nouvelleSeanceSelonLEcran: false);

            Assert.True(VerdictsDuTour.EnfantARepondu(false, false, ouverture, MessagesAvant(FinSeance9)));
        }

        // ---------- La conclusion suivante : le mot posé à 11:51:25 est d'une séance passée ----------

        private static PreparationControle Preparation(DateTime ouverture) => new()
        {
            Pourcent = 60,
            PerimetreConnu = true,
            PretStatut = PretControle.StatutPasPret,
            PretLe = PretLeEnBase,
            DernierePreparationLe = ouverture,
            PretObservation = "La restitution de la formule est acquise aujourd'hui.",
        };

        [Fact]
        public void Conclusion_suivante_le_mot_est_dit_d_une_seance_passee()
        {
            // Séance 10 ouverte par « Continuer la préparation » 40 s après la fin de la 9.
            var (ouverture, _) = Rejouer(nouvelleSeanceSelonLEcran: true, FinSeance9.AddSeconds(40));

            var texte = VerdictPrecedent(Preparation(ouverture), aLArrivee: false);

            Assert.Contains("ce sont tes mots d'une séance passée", texte);
        }

        [Fact]
        public void Conclusion_suivante_avec_l_ouverture_figee_le_mot_passait_pour_du_jour()
        {
            var (ouverture, _) = Rejouer(nouvelleSeanceSelonLEcran: false, FinSeance9.AddSeconds(40));

            var texte = VerdictPrecedent(Preparation(ouverture), aLArrivee: false);

            Assert.DoesNotContain("séance passée", texte);
        }

        // ---------- La règle du rechargement reste (ce qu'elle protège) ----------

        [Fact]
        public void Un_vrai_rechargement_ne_rouvre_toujours_pas()
        {
            // F5 : l'écran a gardé son départ (nouvelleSeance faux), retour en 30 s.
            Assert.False(VerdictsDuTour.RouvreLaPreparation(true, TypeAccueil.Retour, TimeSpan.FromSeconds(30), false));
        }

        [Theory]
        [InlineData(false, 30, false)]  // autre sujet : rouvre
        [InlineData(true, 90, false)]   // absence de plus d'une minute : rouvre
        [InlineData(true, 30, true)]    // l'écran dit « nouvelle séance » : rouvre
        public void Rouvre_dans_les_autres_cas(bool memeSujet, int secondes, bool nouvelleSeance)
        {
            Assert.True(VerdictsDuTour.RouvreLaPreparation(
                memeSujet, TypeAccueil.Retour, TimeSpan.FromSeconds(secondes), nouvelleSeance));
        }

        // ---------- Point 2 : lecture du tableau alignée sur l'application ----------

        [Fact]
        public void Tableau_dernier_bloc_non_ferme()
        {
            var fil = new (string?, string?)[]
            {
                ("assistant", "[ARDOISE] 12 + 7 [/ARDOISE]"),
                ("assistant", "On reprend.\n[ARDOISE] Lina a 2 paquets de 3 bonbons."),
            };

            Assert.Equal("Lina a 2 paquets de 3 bonbons.", TableauPrecedent.DernierContenu(fil));
        }

        [Fact]
        public void Tableau_balise_en_minuscules()
        {
            var fil = new (string?, string?)[] { ("assistant", "[ardoise] 2 × 3 = 6 [/ardoise]") };

            Assert.Equal("2 × 3 = 6", TableauPrecedent.DernierContenu(fil));
        }

        [Fact]
        public void Tableau_trop_long_coupe_en_fin_de_ligne()
        {
            var lignes = string.Join("\n", Enumerable.Range(1, 80).Select(i => $"ligne {i} = {i * 7}"));
            var contenu = TableauPrecedent.DernierContenu(new (string?, string?)[] { ("assistant", $"[ARDOISE]{lignes}[/ARDOISE]") });

            Assert.NotNull(contenu);
            Assert.EndsWith(" […]", contenu);
            var dernierLigne = contenu![..^4].Split('\n')[^1];
            Assert.Matches(@"^ligne (\d+) = \d+$", dernierLigne); // jamais « ligne 43 = 3 » coupé au milieu
            var n = int.Parse(System.Text.RegularExpressions.Regex.Match(dernierLigne, @"^ligne (\d+)").Groups[1].Value);
            Assert.Equal($"ligne {n} = {n * 7}", dernierLigne);
        }
    }
}
