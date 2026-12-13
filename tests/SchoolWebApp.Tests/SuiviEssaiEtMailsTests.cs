using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Dal.Repositories;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// LE 1ER COURS DE L'ESSAI (Min's, 12/12/2026, oui 6820) : cas figés AVANT le code (S, H, R, C, P de
    /// `taches-mins/fait/2026-12-12-1300-…`). Sans base réelle (requêtes vérifiées par `ToQueryString`), sans envoi réel,
    /// aucun appel au modèle d'IA.
    /// </summary>
    public class SuiviEssaiEtMailsTests
    {
        // 12/12/2026 : heure d'hiver, Paris = UTC + 1.
        private static DateTime Utc(int jour, int heure, int minute = 0) => new(2026, 12, jour, heure, minute, 0, DateTimeKind.Utc);
        private static DateTime Paris(DateTime utc) => HeureFrance.Locale(utc);

        // ------------------------------------------------------------------ H : heure choisie (pur)
        [Fact]
        public void H1_heure_valide_acceptee()
        {
            var maintenant = Utc(12, 14); // 15 h Paris
            var heure = Utc(12, 17, 30);  // 18 h 30 Paris
            Assert.Null(PremierCoursEssai.RefusHeure(heure, Paris(heure), maintenant));
            var demain = Utc(13, 18, 30); // demain 19 h 30 Paris
            Assert.Null(PremierCoursEssai.RefusHeure(demain, Paris(demain), maintenant));
        }

        [Fact]
        public void H2_hors_8h_21h_refusee()
        {
            var maintenant = Utc(12, 5);
            var t759 = Utc(12, 6, 59);  // 7 h 59 Paris
            var t2101 = Utc(12, 20, 1); // 21 h 01 Paris
            var t21 = Utc(12, 20, 0);   // 21 h Paris : borne acceptée
            Assert.NotNull(PremierCoursEssai.RefusHeure(t759, Paris(t759), maintenant));
            Assert.NotNull(PremierCoursEssai.RefusHeure(t2101, Paris(t2101), maintenant));
            Assert.Null(PremierCoursEssai.RefusHeure(t21, Paris(t21), maintenant));
        }

        [Fact]
        public void H3_passee_ou_trop_lointaine_refusee()
        {
            var maintenant = Utc(12, 17);
            var passee = Utc(12, 16, 30);
            var lointaine = Utc(14, 17, 30);
            Assert.NotNull(PremierCoursEssai.RefusHeure(passee, Paris(passee), maintenant));
            Assert.NotNull(PremierCoursEssai.RefusHeure(lointaine, Paris(lointaine), maintenant));
        }

        // ------------------------------------------------------------------ R : décision du rappel (pur)
        [Fact]
        public void R_decisions()
        {
            var heure = Utc(12, 17, 30);
            Assert.Equal(PremierCoursEssai.DecisionRappel.Attendre, PremierCoursEssai.Rappel(heure, heure.AddMinutes(-1), false, true));   // R5
            Assert.Equal(PremierCoursEssai.DecisionRappel.Envoyer, PremierCoursEssai.Rappel(heure, heure, false, true));                   // R2
            Assert.Equal(PremierCoursEssai.DecisionRappel.Envoyer, PremierCoursEssai.Rappel(heure, heure.AddMinutes(30), false, true));
            Assert.Equal(PremierCoursEssai.DecisionRappel.Manquer, PremierCoursEssai.Rappel(heure, heure.AddMinutes(31), false, true));    // R4
            Assert.Equal(PremierCoursEssai.DecisionRappel.Annuler, PremierCoursEssai.Rappel(heure, heure.AddMinutes(-60), true, true));    // R3
            Assert.Equal(PremierCoursEssai.DecisionRappel.Annuler, PremierCoursEssai.Rappel(heure, heure, false, false));                  // plus en essai
        }

        // ------------------------------------------------------------------ C : compte rendu dû (pur)
        [Fact]
        public void C_compte_rendu_du()
        {
            var premier = Utc(12, 15);
            var fin = Utc(12, 15, 20);
            var maintenant = fin.AddHours(1); // 17 h 20 Paris
            Assert.True(PremierCoursEssai.CompteRenduDu(maintenant, Paris(maintenant), premier, fin, 600));                        // C1
            Assert.False(PremierCoursEssai.CompteRenduDu(maintenant.AddMinutes(-1), Paris(maintenant), premier, fin, 600));        // C2
            Assert.False(PremierCoursEssai.CompteRenduDu(maintenant, Paris(maintenant), premier, fin, 1800));                     // C3
            var nuit = Utc(12, 21, 30); // 22 h 30 Paris
            Assert.False(PremierCoursEssai.CompteRenduDu(nuit, Paris(nuit), premier, fin, 600));                                  // C6
            var tard = Utc(16, 10);
            Assert.False(PremierCoursEssai.CompteRenduDu(tard, Paris(tard), premier, fin, 600));                                  // C7
        }

        // ------------------------------------------------------------------ P5 : relance J+1 décalée (pur)
        [Fact]
        public void P5_relance_J1_decalee_si_heure_choisie()
        {
            Assert.Equal(0, PremierCoursEssai.EtapeRelance(1, 1, true));
            Assert.Equal(1, PremierCoursEssai.EtapeRelance(1, 2, true));  // J+2 : elle part
            Assert.Equal(1, PremierCoursEssai.EtapeRelance(1, 1, false));
            Assert.Equal(2, PremierCoursEssai.EtapeRelance(2, 3, true));
        }

        // ------------------------------------------------------------------ S : suivi rendu au parent (pur)
        private static EtatQuota Etat(bool essai = true, int consommees = 12, bool pause = false, params QuotaEnfant[] enfants) => new()
        {
            EstEssai = essai, EnPause = pause, MinutesAllouees = 30, MinutesConsommees = consommees,
            MinutesPlafondEnfant = 30, Enfants = [.. enfants],
        };

        private static QuotaEnfant Enfant(int id, string prenom, int consommees, bool archive = false) =>
            new() { EleveId = id, Prenom = prenom, MinutesConsommees = consommees, MinutesPlafond = 30, Archive = archive };

        [Fact]
        public void S2_hors_essai_rien_d_autre()
        {
            var s = PremierCoursEssai.Suivi(Etat(essai: false, enfants: Enfant(1, "Léa", 0)), [], Utc(12, 17));
            Assert.False(s.EstEssai);
            Assert.Empty(s.Enfants);
            Assert.Null(s.HeurePremierCours);
        }

        [Fact]
        public void S3_a_S9_par_enfant()
        {
            var rapport = new RapportSeanceResume("Les fractions", "Le même dénominateur", "Mathématiques", Utc(12, 15));
            var s = PremierCoursEssai.Suivi(
                Etat(consommees: 30, pause: true, enfants: [Enfant(1, "Léa", 0), Enfant(2, "Tom", 5), Enfant(3, "Zoé", 25), Enfant(4, "Ancien", 0, archive: true)]),
                [
                    new CoursEnfant(1, 0, null, null),
                    new CoursEnfant(2, 1, Utc(12, 14), null),
                    new CoursEnfant(3, 2, Utc(12, 15), rapport),
                ],
                Utc(12, 17, 30));

            Assert.True(s.EstEssai);
            Assert.True(s.EnPause);                                // S8
            Assert.Equal(0, s.MinutesRestantes);                   // S6
            Assert.Equal([1, 2, 3], s.Enfants.Select(e => e.EleveId)); // S9 : l'archivé est absent
            var lea = s.Enfants[0];
            Assert.Equal((0, (DateTime?)null, (RapportSeanceResume?)null), (lea.NombreCours, lea.DateDernierCours, lea.DernierRapport)); // S3
            var tom = s.Enfants[1];
            Assert.Equal(1, tom.NombreCours);                      // S4
            Assert.NotNull(tom.DateDernierCours);
            Assert.Null(tom.DernierRapport);
            var zoe = s.Enfants[2];
            Assert.Same(rapport, zoe.DernierRapport);              // S5 / S7 : son rapport, pas celui d'un frère
            Assert.Equal(("Les fractions", "Le même dénominateur"), (zoe.Travaille, zoe.ARevoir));
            Assert.Equal((null, null), (tom.Travaille, tom.ARevoir));
            Assert.Equal(0, zoe.MinutesRestantes);                 // S6 : pot épuisé → 0
            Assert.Equal(30, zoe.MinutesUtilisees);                // contrat de Minamba : minutes du FOYER
            Assert.Equal(25, zoe.MinutesUtiliseesEnfant);          // la part de l'enfant, en plus
            Assert.Equal(Utc(12, 17, 30), s.HeurePremierCours);    // H7
            Assert.False(s.AfficherEssai10);                       // éteint par défaut
        }

        [Fact]
        public void Contrat_JSON_de_Minamba_noms_des_champs()
        {
            var s = PremierCoursEssai.Suivi(
                Etat(consommees: 10, enfants: [Enfant(7, "Léa", 10)]),
                [new CoursEnfant(7, 1, Utc(11, 17, 42), new RapportSeanceResume("les fractions", "le dénominateur", "Maths", Utc(11, 17, 43)))],
                Utc(12, 17, 30));

            var json = System.Text.Json.JsonSerializer.Serialize(s, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            foreach (var champ in new[] { "\"heurePremierCours\":\"2026-12-12T17:30:00Z\"", "\"afficherEssai10\":false", "\"eleveId\":7",
                         "\"prenom\":\"Léa\"", "\"nombreCours\":1", "\"travaille\":\"les fractions\"", "\"a_revoir\":\"le dénominateur\"",
                         "\"minutesUtilisees\":10", "\"minutesRestantes\":20", "\"dateDernierCours\":\"2026-12-11T17:42:00Z\"" })
            {
                Assert.Contains(champ, System.Text.RegularExpressions.Regex.Unescape(json));
            }
        }

        // ------------------------------------------------------------------ requêtes (traduction SQL Server, sans base)
        private static SchoolWebAppDatabaseContext Contexte() =>
            new(new DbContextOptionsBuilder<SchoolWebAppDatabaseContext>()
                .UseSqlServer("Server=aucun.invalid;Database=SCHOOL_Database_Test;TrustServerCertificate=True;").Options);

        [Fact]
        public void S10_lecture_des_enfants_se_traduit_en_SQL_sans_ecriture()
        {
            using var c = Contexte();
            var sql = new SuiviEssaiRepository(c).RequeteCoursEnfants(7).ToQueryString();
            Assert.Contains("[RapportSeance]", sql);
            Assert.Contains("[Conversation]", sql);
            Assert.StartsWith("DECLARE", sql.TrimStart());
            Assert.DoesNotContain("INSERT", sql);
            Assert.DoesNotContain("UPDATE", sql);
        }

        [Fact]
        public void Les_cibles_rappel_et_compte_rendu_se_traduisent_en_SQL()
        {
            using var c = Contexte();
            var depot = new SuiviEssaiRepository(c);
            var maintenant = Utc(12, 17);
            var rappels = depot.RequeteRappels(maintenant, ["adam@exemple.invalid"], maintenant).ToQueryString();
            Assert.Contains("[EnvoiAutomatique]", rappels);
            Assert.Contains("[MailBanni]", rappels);

            var cr = depot.RequeteCompteRendu(maintenant.AddDays(-3), maintenant.AddHours(-1), ["adam@exemple.invalid"], maintenant).ToQueryString();
            Assert.Contains("[RapportSeance]", cr);
            Assert.Contains("[ConsommationEleve]", cr);
            Assert.Contains("[DesabonnementMail]", cr);
            Assert.Contains("[vw_ForfaitAbonnement]", cr); // S1 : le pot réel, recharges comprises
        }

        /// <summary>S2 : la ligne « Programme » n'entre dans les requêtes que sous la condition `rappelActif`.</summary>
        [Fact]
        public void S2_lignes_programme_conditionnees_au_rappel_allume_en_SQL()
        {
            using var c = Contexte();
            var depot = new SuiviEssaiRepository(c);
            foreach (var actif in new[] { true, false })
            {
                var heure = depot.RequeteAvecHeureChoisie([1, 2], actif).ToQueryString();
                var jour = depot.RequeteEnvoisDuJour([1, 2], Utc(12, 23), Utc(13, 23), actif).ToQueryString();
                foreach (var sql in new[] { heure, jour })
                {
                    Assert.Contains("[EnvoiAutomatique]", sql);
                    if (actif) Assert.Contains("N'Programme'", sql); else Assert.DoesNotContain("Programme", sql);
                    Assert.DoesNotContain("UPDATE", sql);
                }
            }
        }

        /// <summary>S1 : essai de 90 min (30 + 60 de recharge offerte), 20 utilisées → il en reste 70, pas 10.</summary>
        [Fact]
        public async Task S1_compte_rendu_minutes_restantes_sur_le_pot_reel()
        {
            Assert.Equal(70, PremierCoursEssai.MinutesRestantes(90 * 60, 20 * 60));
            Assert.Equal(0, PremierCoursEssai.MinutesRestantes(30 * 60, 40 * 60));

            var b = Construire(candidats: [Candidat(1, rapport: true, secondes: 20 * 60) with { SecondesAllouees = 90 * 60 }]);
            await b.Service.ComptesRendusAsync(Utc(12, 16));
            Assert.Equal("70", b.Envois.Single().Valeurs["minutesRestantes"]);
        }

        [Fact]
        public void S2_rappelActif_dans_le_suivi_et_le_JSON()
        {
            var eteint = PremierCoursEssai.Suivi(Etat(enfants: [Enfant(7, "Léa", 0)]), [], null);
            Assert.False(eteint.RappelActif);
            var allume = PremierCoursEssai.Suivi(Etat(enfants: [Enfant(7, "Léa", 0)]), [], null, rappelActif: true);
            var json = System.Text.Json.JsonSerializer.Serialize(allume, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
            Assert.Contains("\"rappelActif\":true", json);
        }

        // ------------------------------------------------------------------ service (faux journal, faux envoi)
        private sealed record Envoi(string Destinataire, string Sujet, IDictionary<string, string> Valeurs);

        private sealed class SessionFactice(List<Envoi> envois, bool reussit) : ISessionEnvoi
        {
            public int Envoyes { get; private set; }
            public int Echecs => 0;

            public Task<bool> EnvoyerAsync(string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs,
                CancellationToken ct = default) => EnvoyerAsync(destinataire, sujet, gabarit, valeurs, null, null, null, ct);

            public Task<bool> EnvoyerAsync(string destinataire, string sujet, string gabarit, IDictionary<string, string> valeurs,
                IReadOnlyList<PieceMail>? images, IReadOnlyList<PieceMail>? documents, IReadOnlyDictionary<string, string>? enTetes,
                CancellationToken ct = default)
            {
                if (!reussit) return Task.FromResult(false);
                envois.Add(new Envoi(destinataire, sujet, new Dictionary<string, string>(valeurs)));
                Envoyes++;
                return Task.FromResult(true);
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        private sealed class Banc
        {
            public required PremierCoursEssaiService Service { get; init; }
            public required List<Envoi> Envois { get; init; }
            public required Mock<ISuiviEssaiRepository> Suivi { get; init; }
            public required Mock<IEnvoiAutomatiqueRepository> Journal { get; init; }
            public required HashSet<string> Reserves { get; init; }
        }

        private static Banc Construire(
            IReadOnlyList<RappelProgramme>? rappels = null,
            IReadOnlyList<CandidatCompteRendu>? candidats = null,
            HashSet<int>? dejaServis = null,
            bool rappelActif = true, bool crActif = true, bool crSansActif = true, bool prise = true)
        {
            var modeles = new Mock<IModeleMailRepository>();
            foreach (var (code, id, actif) in new[]
                     {
                         (CodeModeleMail.RappelPremierCours, 60, rappelActif),
                         (CodeModeleMail.CompteRenduPremierCours, 61, crActif),
                         (CodeModeleMail.CompteRenduPremierCoursSansRapport, 62, crSansActif),
                     })
            {
                modeles.Setup(m => m.GetParCodeAsync(code, It.IsAny<CancellationToken>())).ReturnsAsync(new ModeleMailDetail
                {
                    Id = id, Code = code, Nature = NatureModeleMail.Automatique, Nom = code, Sujet = code, Titre = "t",
                    Texte = "Bonjour {{prenom}}", Actif = actif,
                });
                modeles.Setup(m => m.GetPiecesAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
            }

            // Faux composeur : le sujet = le code du modèle, les valeurs = les variables à plat.
            var composeur = new Mock<IComposeurModeleMail>();
            composeur.Setup(c => c.Composer(It.IsAny<ModeleMailDetail>(), It.IsAny<IReadOnlyList<PieceModeleMailContenu>>(),
                    It.IsAny<IReadOnlyDictionary<string, ValeurVariable>?>(), It.IsAny<string?>()))
                .Returns((ModeleMailDetail m, IReadOnlyList<PieceModeleMailContenu> _, IReadOnlyDictionary<string, ValeurVariable>? v, string? _) =>
                    new CourrielCompose(m.Code!, v!.ToDictionary(kv => kv.Key, kv => kv.Value.Texte), [], []));

            var suivi = new Mock<ISuiviEssaiRepository>();
            suivi.Setup(s => s.GetRappelsAsync(It.IsAny<DateTime>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(rappels ?? []);
            suivi.Setup(s => s.PrendreRappelAsync(It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(prise);
            suivi.Setup(s => s.GetCandidatsCompteRenduAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<IReadOnlyCollection<string>>(),
                    It.IsAny<DateTime>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(candidats ?? []);
            suivi.Setup(s => s.GetParentsDejaServisAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(dejaServis ?? []);

            var reserves = new HashSet<string>();
            var journal = new Mock<IEnvoiAutomatiqueRepository>();
            journal.Setup(j => j.ReserverAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string code, int _, string? cle, DateTime _, CancellationToken _) =>
                    // L'index unique (code, clé) + la requête qui écarte un foyer déjà servi par l'une OU l'autre version.
                    reserves.Add(cle!) ? reserves.Count : (int?)null);

            var envois = new List<Envoi>();
            var email = new Mock<IServiceEmail>();
            email.Setup(e => e.OuvrirSession()).Returns(() => new SessionFactice(envois, true));

            var service = new PremierCoursEssaiService(
                modeles.Object, journal.Object, suivi.Object, composeur.Object, email.Object,
                new ConfigurationBuilder().Build(), Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }),
                NullLogger<PremierCoursEssaiService>.Instance);

            return new Banc { Service = service, Envois = envois, Suivi = suivi, Journal = journal, Reserves = reserves };
        }

        private static RappelProgramme Rappel(int id, DateTime heure, bool cours = false, bool essai = true, string? mail = null) =>
            new(100 + id, id, mail ?? $"p{id}@famille.fr", "Camille", heure, cours, essai, "Léa");

        [Fact]
        public async Task R1_modele_eteint_rien_ne_bouge()
        {
            var b = Construire(rappels: [Rappel(1, Utc(12, 17, 30))], rappelActif: false);
            Assert.Null(await b.Service.RappelsAsync(Utc(12, 17, 30)));
            Assert.Empty(b.Envois);
            b.Suivi.Verify(s => s.CloreRappelAsync(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            b.Suivi.Verify(s => s.GetRappelsAsync(It.IsAny<DateTime>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task R2_R3_R4_R5_un_passage()
        {
            var maintenant = Utc(12, 17, 35); // 18 h 35 Paris
            var b = Construire(rappels:
            [
                Rappel(1, Utc(12, 17, 30)),               // R2 : part
                Rappel(2, Utc(12, 17, 30), cours: true),  // R3 : annulé
                Rappel(3, Utc(12, 16, 30)),               // R4 : 65 min de retard → manqué
                Rappel(4, Utc(12, 18, 30), cours: false), // R5 : pas encore (la requête peut le rendre si un cours… ici non)
                Rappel(5, Utc(12, 17, 30), mail: "x@exemple.test"), // compte de test : annulé
            ]);

            var resultat = await b.Service.RappelsAsync(maintenant);
            Assert.Equal(["p1@famille.fr"], b.Envois.Select(e => e.Destinataire));
            Assert.Equal("18 h 30", b.Envois[0].Valeurs["heure"]);
            Assert.Equal("Léa", b.Envois[0].Valeurs["prenomEnfant"]);
            b.Journal.Verify(j => j.MarquerAsync(101, StatutEnvoiAutomatique.Envoye, It.IsAny<CancellationToken>()), Times.Once);
            b.Suivi.Verify(s => s.CloreRappelAsync(102, PremierCoursEssai.StatutAnnule, It.IsAny<CancellationToken>()), Times.Once);
            b.Suivi.Verify(s => s.CloreRappelAsync(103, PremierCoursEssai.StatutManque, It.IsAny<CancellationToken>()), Times.Once);
            b.Suivi.Verify(s => s.CloreRappelAsync(104, It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
            b.Suivi.Verify(s => s.CloreRappelAsync(105, PremierCoursEssai.StatutAnnule, It.IsAny<CancellationToken>()), Times.Once);
            Assert.StartsWith("1 rappel(s) envoyé(s), 2 annulé(s), 1 manqué(s)", resultat);
        }

        [Fact]
        public async Task R6_deja_pris_par_un_autre_passage_ne_part_pas()
        {
            var b = Construire(rappels: [Rappel(1, Utc(12, 17, 30))], prise: false);
            await b.Service.RappelsAsync(Utc(12, 17, 31));
            Assert.Empty(b.Envois);
        }

        private static CandidatCompteRendu Candidat(int id, bool rapport, int secondes = 600, string? mail = null) =>
            new(id, mail ?? $"p{id}@famille.fr", "Camille", Utc(12, 14), Utc(12, 14, 20), secondes, 1800, "Léa",
                rapport ? new RapportSeanceResume("Les fractions", "Le même dénominateur", "Mathématiques", Utc(12, 14, 21)) : null);

        [Fact]
        public async Task C4_C5_version_A_et_B_une_fois_par_foyer()
        {
            var maintenant = Utc(12, 16); // 17 h Paris
            var b = Construire(candidats: [Candidat(1, rapport: true), Candidat(2, rapport: false)]);

            await b.Service.ComptesRendusAsync(maintenant);
            Assert.Equal(2, b.Envois.Count);
            var a = b.Envois.Single(e => e.Destinataire == "p1@famille.fr");
            Assert.Equal(CodeModeleMail.CompteRenduPremierCours, a.Sujet);
            Assert.Equal("Les fractions", a.Valeurs["travaille"]);
            Assert.Equal("Le même dénominateur", a.Valeurs["aRevoir"]);
            Assert.Equal("20", a.Valeurs["minutesRestantes"]);
            var sansRapport = b.Envois.Single(e => e.Destinataire == "p2@famille.fr");
            Assert.Equal(CodeModeleMail.CompteRenduPremierCoursSansRapport, sansRapport.Sujet);
            Assert.Equal(string.Empty, sansRapport.Valeurs["travaille"]); // aucune phrase sur ce qui a été travaillé

            // C5 : le passage suivant ne renvoie rien (clé parent:{id} prise).
            await b.Service.ComptesRendusAsync(maintenant.AddMinutes(5));
            Assert.Equal(2, b.Envois.Count);
            Assert.Equal(["parent:1", "parent:2"], b.Reserves.Order());
        }

        [Fact]
        public async Task C8_version_eteinte_et_C6_nuit()
        {
            var b = Construire(candidats: [Candidat(1, rapport: true), Candidat(2, rapport: false)], crActif: false);
            await b.Service.ComptesRendusAsync(Utc(12, 16));
            Assert.Equal(["p2@famille.fr"], b.Envois.Select(e => e.Destinataire));

            var nuit = Construire(candidats: [Candidat(1, rapport: true)]);
            Assert.Null(await nuit.Service.ComptesRendusAsync(Utc(12, 21, 30))); // 22 h 30 Paris
            Assert.Empty(nuit.Envois);
        }

        [Fact]
        public async Task P2_P3_deja_servi_aujourd_hui_reporte()
        {
            var b = Construire(candidats: [Candidat(1, rapport: true), Candidat(2, rapport: true)], dejaServis: [1]);
            var resultat = await b.Service.ComptesRendusAsync(Utc(12, 16));
            Assert.Equal(["p2@famille.fr"], b.Envois.Select(e => e.Destinataire));
            Assert.Contains("1 reporté(s)", resultat);
            Assert.DoesNotContain("parent:1", b.Reserves);
        }

        [Fact]
        public async Task C3_essai_epuise_pas_de_compte_rendu()
        {
            var b = Construire(candidats: [Candidat(1, rapport: true, secondes: 1800)]);
            Assert.Null(await b.Service.ComptesRendusAsync(Utc(12, 16)));
            Assert.Empty(b.Envois);
        }

        // ------------------------------------------------------------------ P5 / P2 dans la relance « essai non commencé »
        [Fact]
        public async Task P5_P2_relance_J1_decalee_et_jamais_le_jour_d_un_autre_courriel()
        {
            var (relance, envois, suivi) = BancRelance(rappelActif: true);

            await relance.ExecuterAsync(Utc(12, 17, 5)); // 18 h 05 Paris, J+1
            Assert.Equal(["p3@famille.fr"], envois.Select(e => e.Destinataire));
            suivi.Verify(s => s.GetParentsAvecHeureChoisieAsync(It.IsAny<IReadOnlyCollection<int>>(), true, It.IsAny<CancellationToken>()), Times.Once);

            // J+2 : le parent 1 reçoit sa relance décalée (rattrapage déjà prévu par Etape).
            envois.Clear();
            suivi.Setup(s => s.GetParentsDejaServisAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([]);
            await relance.ExecuterAsync(Utc(13, 17, 5));
            Assert.Contains("p1@famille.fr", envois.Select(e => e.Destinataire));
        }

        /// <summary>
        /// CONTRÔLE D'ISMAIL S2 : rappel ÉTEINT → la relance J+1 part normalement au parent qui a choisi une heure (sa ligne
        /// « Programme » ne compte pas), et les dépôts sont interrogés avec `rappelActif = false`.
        /// </summary>
        [Fact]
        public async Task S2_rappel_eteint_relance_J1_normale_malgre_une_heure_choisie()
        {
            var (relance, envois, suivi) = BancRelance(rappelActif: false);

            await relance.ExecuterAsync(Utc(12, 17, 5)); // 18 h 05 Paris, J+1
            Assert.Equal(["p1@famille.fr", "p3@famille.fr"], envois.Select(e => e.Destinataire).Order());
            suivi.Verify(s => s.GetParentsAvecHeureChoisieAsync(It.IsAny<IReadOnlyCollection<int>>(), false, It.IsAny<CancellationToken>()), Times.Once);
            suivi.Verify(s => s.GetParentsDejaServisAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), false, It.IsAny<CancellationToken>()), Times.Once);
        }

        /// <summary>Un rappel « allumé » vide ou en HTML sans marqueur ne compte pas comme allumé.</summary>
        [Fact]
        public void S2_rappel_allume_seulement_si_actif_et_non_vide()
        {
            ModeleMailDetail M(bool actif, string sujet, string texte) => new()
            {
                Id = 60, Code = CodeModeleMail.RappelPremierCours, Nature = NatureModeleMail.Automatique, Nom = "r",
                Sujet = sujet, Titre = "t", Texte = texte, Actif = actif,
            };
            Assert.True(PremierCoursEssaiService.EstAllume(M(true, "Sujet", "Bonjour")));
            Assert.False(PremierCoursEssaiService.EstAllume(M(false, "Sujet", "Bonjour")));
            Assert.False(PremierCoursEssaiService.EstAllume(M(true, " ", "Bonjour")));
            Assert.False(PremierCoursEssaiService.EstAllume(M(true, "Sujet", "")));
            Assert.False(PremierCoursEssaiService.EstAllume(M(true, "Sujet", "<p>brut</p>")));
            Assert.False(PremierCoursEssaiService.EstAllume(null));
        }

        private static (RelanceEssaiNonCommenceService, List<Envoi>, Mock<ISuiviEssaiRepository>) BancRelance(bool rappelActif)
        {
            var modeles = new Mock<IModeleMailRepository>();
            modeles.Setup(m => m.GetParCodeAsync(CodeModeleMail.RappelPremierCours, It.IsAny<CancellationToken>())).ReturnsAsync(new ModeleMailDetail
            {
                Id = 60, Code = CodeModeleMail.RappelPremierCours, Nature = NatureModeleMail.Automatique, Nom = "r", Sujet = "r",
                Titre = "t", Texte = "Bonjour {{prenom}}", Actif = rappelActif,
            });
            foreach (var (code, id) in new[] { (CodeModeleMail.EssaiNonCommence, 40), (CodeModeleMail.EssaiNonCommenceSansEnfant, 41) })
            {
                modeles.Setup(m => m.GetParCodeAsync(code, It.IsAny<CancellationToken>())).ReturnsAsync(new ModeleMailDetail
                {
                    Id = id, Code = code, Nature = NatureModeleMail.Automatique, Nom = code, Sujet = code, Titre = "t",
                    Texte = "Bonjour {{prenom}}", Actif = true,
                });
                modeles.Setup(m => m.GetPiecesAsync(id, It.IsAny<CancellationToken>())).ReturnsAsync([]);
            }

            var composeur = new Mock<IComposeurModeleMail>();
            composeur.Setup(c => c.Composer(It.IsAny<ModeleMailDetail>(), It.IsAny<IReadOnlyList<PieceModeleMailContenu>>(),
                    It.IsAny<IReadOnlyDictionary<string, ValeurVariable>?>(), It.IsAny<string?>()))
                .Returns((ModeleMailDetail m, IReadOnlyList<PieceModeleMailContenu> _, IReadOnlyDictionary<string, ValeurVariable>? _, string? _) =>
                    new CourrielCompose(m.Code!, [], [], []));

            var inscritHier = Utc(11, 10);
            var journal = new Mock<IEnvoiAutomatiqueRepository>();
            journal.Setup(j => j.GetEssaiNonCommenceAsync(It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<IReadOnlyCollection<string>>(),
                    It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([
                    new CandidatEssaiNonCommence(1, "p1@famille.fr", "A", inscritHier, 1, 0, null), // a choisi une heure → demain
                    new CandidatEssaiNonCommence(2, "p2@famille.fr", "B", inscritHier, 1, 0, null), // déjà un courriel aujourd'hui
                    new CandidatEssaiNonCommence(3, "p3@famille.fr", "C", inscritHier, 1, 0, null), // part
                ]);
            // LA REVÉRIFICATION AVANT L'ENVOI (13/12/2026) : situation inchangée dans ce banc.
            journal.Setup(j => j.RelireEssaiNonCommenceAsync(It.IsAny<int>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(),
                    It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<IReadOnlyCollection<string>>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((int id, DateTime _, DateTime _, IReadOnlyCollection<string> _, IReadOnlyCollection<string> _, DateTime _, CancellationToken _) =>
                    new CandidatEssaiNonCommence(id, $"p{id}@famille.fr", "X", inscritHier, 1, 0, null));
            var n = 0;
            journal.Setup(j => j.ReserverAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => ++n);

            // Le faux dépôt fait comme le vrai : la ligne « Programme » du parent 1 ne compte que si le rappel est allumé.
            var suivi = new Mock<ISuiviEssaiRepository>();
            suivi.Setup(s => s.GetParentsAvecHeureChoisieAsync(It.IsAny<IReadOnlyCollection<int>>(), true, It.IsAny<CancellationToken>())).ReturnsAsync([1]);
            suivi.Setup(s => s.GetParentsAvecHeureChoisieAsync(It.IsAny<IReadOnlyCollection<int>>(), false, It.IsAny<CancellationToken>())).ReturnsAsync([]);
            suivi.Setup(s => s.GetParentsDejaServisAsync(It.IsAny<IReadOnlyCollection<int>>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync([2]);

            var envois = new List<Envoi>();
            var email = new Mock<IServiceEmail>();
            email.Setup(e => e.OuvrirSession()).Returns(() => new SessionFactice(envois, true));

            var relance = new RelanceEssaiNonCommenceService(
                modeles.Object, journal.Object, composeur.Object, email.Object, new ConfigurationBuilder().Build(),
                Options.Create(new OptionsEmail { UrlSite = "https://mimia.fr" }), NullLogger<RelanceEssaiNonCommenceService>.Instance,
                suivi.Object);

            return (relance, envois, suivi);
        }

        [Fact]
        public void P4_jour_de_Paris_en_UTC()
        {
            var (debut, fin) = PremierCoursEssaiService.JourDeParis(Paris(Utc(12, 23, 30))); // 00 h 30 le 13 à Paris
            Assert.Equal(Utc(12, 23), debut);
            Assert.Equal(Utc(13, 23), fin);
        }
    }
}
