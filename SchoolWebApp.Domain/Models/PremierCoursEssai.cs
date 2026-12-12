using System.Text.Json.Serialization;

namespace SchoolWebApp.Domain.Models
{
    /// <summary>
    /// LE 1ER COURS DE L'ESSAI — Min's, le 12/12/2026 (oui 6820, plan « prospects vers clients » de Slimane, PASS d'Omar).
    /// Les règles du rappel à l'heure choisie (5 b), du compte rendu du 1er cours (5 a) et de la règle commune « jamais deux
    /// courriels le même jour au même parent », écrites ici une fois, sans base ni horloge (testables).
    ///
    /// L'HEURE CHOISIE N'EST PAS ÉCRITE SUR LE PARENT NI SUR L'ENFANT : elle vit dans le journal des envois automatiques
    /// (`EnvoiAutomatique`, code <see cref="CodeModeleMail.RappelPremierCours"/>, clé `parent:{id}`, statut
    /// <see cref="StatutProgramme"/>, `Occurrence` = l'heure en UTC). Aucune migration.
    /// </summary>
    public static class PremierCoursEssai
    {
        /// <summary>Le rappel attend son heure : la ligne du journal porte l'heure choisie, modifiable.</summary>
        public const string StatutProgramme = "Programme";

        /// <summary>Un cours a commencé avant l'heure : le rappel ne part pas.</summary>
        public const string StatutAnnule = "Annule";

        /// <summary>L'heure est passée depuis plus de <see cref="RetardMaxRappel"/> (serveur arrêté) : il ne part plus.</summary>
        public const string StatutManque = "Manque";

        /// <summary>Les heures possibles d'un rappel (Paris) : de 8 h à 21 h, bornes comprises.</summary>
        public static readonly TimeSpan HeureMin = TimeSpan.FromHours(8);
        public static readonly TimeSpan HeureMax = TimeSpan.FromHours(21);

        /// <summary>On ne choisit pas une heure plus de 48 h à l'avance (les créneaux de l'écran : ce soir ou demain).</summary>
        public static readonly TimeSpan HorizonMax = TimeSpan.FromHours(48);

        /// <summary>Un rappel en retard de plus de 30 min (serveur arrêté) n'est pas rattrapé : « à 18 h 30 » reçu à 20 h serait faux.</summary>
        public static readonly TimeSpan RetardMaxRappel = TimeSpan.FromMinutes(30);

        /// <summary>Le compte rendu part 1 h après la fin du cours (dernier message).</summary>
        public static readonly TimeSpan DelaiCompteRendu = TimeSpan.FromHours(1);

        /// <summary>
        /// PAS DE RATTRAPAGE MASSIF À LA MISE EN LIGNE : seul un 1er cours de moins de 3 jours donne un compte rendu.
        /// </summary>
        public const int AgeMaxCompteRenduJours = 3;

        /// <summary>« Moins de 30 minutes utilisées » : au-delà, c'est le courriel « temps épuisé » qui parle.</summary>
        public const int SecondesEssai = 30 * 60;

        /// <summary>Les envois automatiques de ce lot (et de la règle commune) partent entre 8 h et 21 h (Paris).</summary>
        public static bool DansLaJournee(DateTime heureParis) =>
            heureParis.TimeOfDay >= HeureMin && heureParis.TimeOfDay < HeureMax;

        public static string Cle(int parentId) => $"parent:{parentId}";

        /// <summary>
        /// L'heure choisie par le parent est-elle acceptable ? Null si oui, sinon la raison (affichable).
        /// `heureParis` = l'heure choisie convertie à Paris ; `maintenantUtc` / `heureUtc` pour le passé et l'horizon.
        /// </summary>
        public static string? RefusHeure(DateTime heureUtc, DateTime heureParis, DateTime maintenantUtc)
        {
            if (heureParis.TimeOfDay < HeureMin || heureParis.TimeOfDay > HeureMax)
                return "Choisissez une heure entre 8 h et 21 h.";
            if (heureUtc <= maintenantUtc)
                return "Cette heure est déjà passée.";
            if (heureUtc - maintenantUtc > HorizonMax)
                return "Choisissez une heure aujourd’hui ou demain.";
            return null;
        }

        /// <summary>Un texte vide ou blanc devient null : l'écran n'affiche alors pas la ligne.</summary>
        private static string? Vide(string? texte) => string.IsNullOrWhiteSpace(texte) ? null : texte.Trim();

        /// <summary>Ce que devient un rappel programmé à ce tour.</summary>
        public enum DecisionRappel { Attendre, Envoyer, Annuler, Manquer }

        public static DecisionRappel Rappel(DateTime heureUtc, DateTime maintenantUtc, bool unCoursACommence, bool essaiActif)
        {
            if (unCoursACommence || !essaiActif) return DecisionRappel.Annuler;
            if (maintenantUtc < heureUtc) return DecisionRappel.Attendre;
            if (maintenantUtc - heureUtc > RetardMaxRappel) return DecisionRappel.Manquer;
            return DecisionRappel.Envoyer;
        }

        /// <summary>
        /// Le compte rendu du 1er cours part-il maintenant ? 1 h après le dernier message (aucun cours en train), moins de
        /// 30 min utilisées, 1er cours de moins de 3 jours, entre 8 h et 21 h (Paris).
        /// </summary>
        public static bool CompteRenduDu(
            DateTime maintenantUtc, DateTime heureParis, DateTime premierCoursUtc, DateTime dernierMessageUtc, int secondesUtilisees)
        {
            if (!DansLaJournee(heureParis)) return false;
            if (secondesUtilisees >= SecondesEssai) return false;
            if (maintenantUtc - dernierMessageUtc < DelaiCompteRendu) return false;
            if (maintenantUtc - premierCoursUtc > TimeSpan.FromDays(AgeMaxCompteRenduJours)) return false;
            return true;
        }

        /// <summary>
        /// LA RELANCE J+1 « ESSAI NON COMMENCÉ » EST DÉCALÉE AU LENDEMAIN quand le parent a choisi une heure de 1er cours :
        /// le rappel lui parle déjà ce jour-là. Elle part à J+2 (rattrapage déjà prévu par <see cref="RelanceEssaiNonCommence.Etape"/>).
        /// </summary>
        public static int EtapeRelance(int etape, int ageJours, bool aChoisiUneHeure) =>
            etape == 1 && ageJours == 1 && aChoisiUneHeure ? 0 : etape;

        /// <summary>
        /// LE SUIVI RENDU AU PARENT : les minutes viennent de l'état du quota (les mêmes chiffres que `mon-quota`), les cours
        /// et rapports de la lecture des enfants. Hors essai : rien d'autre que `EstEssai = false`. Enfants archivés : absents.
        /// </summary>
        public static SuiviEssai Suivi(
            EtatQuota etat, IReadOnlyList<CoursEnfant> cours, DateTime? heurePremierCours, bool afficherEssai10 = false,
            bool rappelActif = false)
        {
            if (!etat.EstEssai)
            {
                return new SuiviEssai(false, etat.EnPause, false, etat.MinutesAllouees, etat.MinutesConsommees, etat.MinutesRestantes,
                    null, []);
            }

            var parEleve = cours.ToDictionary(c => c.EleveId);
            var enfants = etat.Enfants
                .Where(e => !e.Archive)
                .Select(e =>
                {
                    parEleve.TryGetValue(e.EleveId, out var c);
                    var rapport = c?.DernierRapport;
                    return new SuiviEssaiEnfant(
                        e.EleveId, e.Prenom, c?.NombreCours ?? 0,
                        Vide(rapport?.Travaille), Vide(rapport?.ARevoir),
                        etat.MinutesConsommees, etat.MinutesRestantes,
                        c?.DateDernierCours, e.MinutesConsommees, rapport);
                })
                .ToList();

            return new SuiviEssai(true, etat.EnPause, afficherEssai10, etat.MinutesAllouees, etat.MinutesConsommees, etat.MinutesRestantes,
                heurePremierCours, enfants, rappelActif);
        }

        /// <summary>
        /// LES MINUTES RESTANTES DU COMPTE RENDU (contrôle d'Ismail S1, 12/12/2026) : sur le pot RÉEL de l'essai
        /// (`vw_ForfaitAbonnement.minutes_allouees`, recharges offertes comprises), jamais « 30 − consommées ».
        /// Exemple : 90 min allouées, 20 utilisées → 70.
        /// </summary>
        public static int MinutesRestantes(int secondesAllouees, int secondesUtilisees) =>
            Math.Max(0, secondesAllouees - secondesUtilisees) / 60;
    }

    /// <summary>Le dernier rapport de séance d'un enfant, tel que le parent le voit (lecture seule).</summary>
    public record RapportSeanceResume(string? Travaille, string? ARevoir, string? Matiere, DateTime Date);

    /// <summary>Les cours d'un enfant du foyer : combien, le dernier, et son dernier rapport.</summary>
    public record CoursEnfant(int EleveId, int NombreCours, DateTime? DateDernierCours, RapportSeanceResume? DernierRapport);

    /// <summary>
    /// Un enfant dans le suivi de l'essai (route GET /abonnements/essai/suivi), au CONTRAT DE MINAMBA
    /// (`revues/2026-12-12-prospects-clients/CONTRAT-JSON-bandeau-essai.md`) : `travaille` et `a_revoir` (tiret bas, nom du
    /// plan) à plat, du DERNIER rapport de l'enfant ; `minutesUtilisees` / `minutesRestantes` = celles de l'essai du FOYER
    /// (mêmes chiffres que `mon-quota`). En plus, sans gêner l'écran : la part de l'enfant et le rapport complet.
    /// </summary>
    public record SuiviEssaiEnfant(
        int EleveId,
        string? Prenom,
        int NombreCours,
        string? Travaille,
        [property: JsonPropertyName("a_revoir")] string? ARevoir,
        int MinutesUtilisees,
        int MinutesRestantes,
        DateTime? DateDernierCours,
        int MinutesUtiliseesEnfant,
        RapportSeanceResume? DernierRapport);

    /// <summary>LE SUIVI DE L'ESSAI POUR LE PARENT : la réponse de GET /abonnements/essai/suivi (contrat avec l'écran).</summary>
    public record SuiviEssai(
        bool EstEssai,
        bool EnPause,
        bool AfficherEssai10,
        int MinutesAllouees,
        int MinutesUtilisees,
        int MinutesRestantes,
        DateTime? HeurePremierCours,
        IReadOnlyList<SuiviEssaiEnfant> Enfants,
        // VRAI seulement si le modèle RAPPEL_1ER_COURS est allumé (et non vide) : sinon aucun rappel ne part, et l'écran
        // masque le choix de l'heure (contrôle d'Ismail S2/F2, 12/12/2026).
        bool RappelActif = false);

    /// <summary>Un rappel programmé dont l'heure approche ou est passée.</summary>
    public record RappelProgramme(
        int LigneId, int ParentId, string Mail, string? Prenom, DateTime HeureUtc, bool UnCoursACommence, bool EssaiActif,
        string? PrenomEnfant);

    /// <summary>Un foyer en essai qui a fait son 1er cours et n'a pas encore reçu son compte rendu.</summary>
    public record CandidatCompteRendu(
        int ParentId, string Mail, string? Prenom, DateTime PremierCoursUtc, DateTime DernierMessageUtc,
        int SecondesUtilisees, int SecondesAllouees, string? PrenomEnfant, RapportSeanceResume? DernierRapport);
}
