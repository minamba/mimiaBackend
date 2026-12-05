namespace SchoolWebApp.Domain.Models
{
    /// <summary>
    /// Les courriels automatiques connus du planificateur. Le code, et non le
    /// nom affiché, est ce qui les relie au code qui décide à qui ils partent.
    /// </summary>
    public static class CodeModeleMail
    {
        public const string Bilans = "BILANS";
        public const string Relance = "RELANCE";
        public const string Rappels = "RAPPELS";
        public const string FinEssai = "FIN_ESSAI";
        public const string AvisEssai = "AVIS_ESSAI";
        public const string AvisGeneral = "AVIS_GENERAL";

        /// <summary>
        /// LE PRÉLÈVEMENT REFUSÉ — Camara, le 04/12/2026 : le courriel envoyé au parent abonné au premier prélèvement
        /// refusé, désormais modifiable dans les templates « Automatique ». Il part sur un ÉVÉNEMENT (l'avertissement de
        /// Stripe), pas à une heure : il n'a pas de programmation, seulement un interrupteur.
        /// </summary>
        public const string PrelevementRefuse = "PRELEVEMENT_REFUSE";

        /// <summary>
        /// LE PARRAINAGE RÉCOMPENSÉ — Camara, le 05/12/2026 : écrit au parrain dès qu'un parent qui a utilisé son code
        /// a payé son premier mois. Sur un événement (la facture payée), comme le prélèvement refusé.
        /// </summary>
        public const string ParrainageRecompense = "PARRAINAGE_RECOMPENSE";

        /// <summary>
        /// LA FIN D'ESSAI QUAND LE TEMPS EST ÉPUISÉ — Min's, le 05/12/2026 (4622) : écrit au parent dès qu'il reste 3 minutes
        /// ou moins (0 compris) au temps d'essai, avec le code ESSAI10 mis en valeur s'il a accepté les offres. Sur un
        /// ÉVÉNEMENT (le décompte du temps de séance), une seule fois par parent.
        /// </summary>
        public const string EssaiTempsEpuise = "ESSAI_TEMPS_EPUISE";

        /// <summary>Le reste d'essai, en secondes, à partir duquel « temps épuisé » part (3 minutes, 0 compris).</summary>
        public const int SeuilEssaiTempsEpuiseSecondes = 180;

        /// <summary>Vrai quand le temps d'essai qui reste après un décompte déclenche « temps épuisé » (≤ 180 s).</summary>
        public static bool EssaiPresqueEpuise(int secondesRestantes) => secondesRestantes <= SeuilEssaiTempsEpuiseSecondes;

        /// <summary>
        /// Ceux que le planificateur générique envoie lui-même. Les bilans ont
        /// leur propre envoi, étalé sur plusieurs jours.
        /// </summary>
        public static bool EnvoiGenerique(string? code) => code is FinEssai or AvisEssai or AvisGeneral;

        /// <summary>
        /// Relié à du code qui décide à qui il part. Ceux-là ne se suppriment
        /// pas : le planificateur et l'envoi des bilans les cherchent par leur
        /// code, et les supprimer arrêterait un envoi sans rien dire.
        /// </summary>
        public static bool EstRelieAUnEnvoi(string? code) =>
            code is Bilans or FinEssai or AvisEssai or AvisGeneral or PrelevementRefuse or ParrainageRecompense or EssaiTempsEpuise;

        /// <summary>
        /// PARTI SUR UN ÉVÉNEMENT, PAS À UNE HEURE (04/12/2026) : ni fréquence ni heure, un interrupteur seulement. Le
        /// planificateur ne le touche pas (`EnvoiGenerique` est faux).
        /// </summary>
        public static bool SurEvenement(string? code) => code is PrelevementRefuse or ParrainageRecompense or EssaiTempsEpuise;

        /// <summary>
        /// Un courriel automatique SANS règle d'envoi : Relance, Rappels — Camara,
        /// le 15/09/2026, « ajoute juste le menu » — et tous ceux créés depuis
        /// l'écran. Modifiable, supprimable, mais impossible à programmer tant
        /// que personne n'a écrit à qui il part.
        /// </summary>
        public static bool ReglesADefinir(string? code) => !EstRelieAUnEnvoi(code);

        /// <summary>
        /// PROGRAMMABLE EN CHOISISSANT À QUI IL PART — Camara, le 17/10/2026 :
        /// Relance, Rappels et tout courriel créé depuis l'écran. Ses
        /// destinataires sont une cible (`CibleEnvoi`) choisie dans la
        /// programmation ; il part à chaque envoi à toute la cible.
        /// </summary>
        public static bool EnvoiParCible(string? code) => !EstRelieAUnEnvoi(code);

        /// <summary>
        /// À QUI PART UN COURRIEL RELIÉ À UNE RÈGLE — Camara, le 04/12/2026 : « quand c'est programmé, je ne vois pas à
        /// quel type de parents c'est envoyé ». La règle codée, dite en clair ; null pour un courriel par cible.
        /// </summary>
        public static string? DestinatairesFixes(string? code) => code switch
        {
            Bilans => "Les parents qui ont une formule payante en cours (ni essai, ni pause) : un bilan par enfant.",
            FinEssai => "Les parents dont l’essai se termine le lendemain. L’essai n’a plus de date de fin depuis le 18/10/2026 : ce courriel ne trouve plus personne.",
            AvisEssai => "Les parents inscrits depuis 3 jours qui ont eu un essai, n’ont laissé aucun avis et n’ont jamais reçu cette demande. Sans ceux qui se sont désabonnés des avis.",
            AvisGeneral => "Les abonnés à une formule payante sans avis, à qui aucune demande d’avis n’est partie depuis 3 mois. Sans ceux qui se sont désabonnés des avis.",
            PrelevementRefuse => "Le parent abonné dont le prélèvement vient d’être refusé, dès que Stripe le signale. Une seule fois par impayé : les nouvelles tentatives de Stripe ne renvoient pas de courriel.",
            ParrainageRecompense => "Le parrain, dès qu’un parent qui a utilisé son code de parrainage a payé son premier mois. Un courriel par filleul.",
            EssaiTempsEpuise => "Le parent en essai dès qu’il reste 3 minutes ou moins à son temps d’essai, une seule fois. Pas à celui qui a déjà une formule payante, ni à celui qui a déjà utilisé ESSAI10 ou reçu « Période d’essai ». Le bloc du code ESSAI10 seulement s’il a accepté les offres.",
            _ => null,
        };

        /// <summary>
        /// UN COURRIEL RELIÉ À UNE RÈGLE SE RESTREINT AUX GROUPES DE PARENTS (`SegmentDiffusion`, 04/12/2026) : il ne
        /// part qu'aux parents de sa règle qui sont AUSSI dans au moins un des groupes cochés. Jamais au-delà de la
        /// règle. Les groupes sont rangés dans la colonne `Cible`, inutilisée pour ces courriels.
        /// </summary>
        public static bool SeRestreintParGroupes(string? code) => EstRelieAUnEnvoi(code) && !SurEvenement(code);

        /// <summary>Le code sous lequel le journal range ses envois : un courriel créé depuis l'écran n'en a pas.</summary>
        public static string CodeJournal(string? code, int modeleId) => code ?? $"MODELE:{modeleId}";

        /// <summary>
        /// La catégorie de désabonnement d'un courriel, ou nulle s'il fait
        /// partie du service (bilans, fin d'essai) et part à tous.
        /// </summary>
        public static string? Categorie(string? code) => code switch
        {
            Bilans or FinEssai or PrelevementRefuse or ParrainageRecompense or EssaiTempsEpuise => null,
            AvisEssai or AvisGeneral => CategorieDesabonnement.Avis,
            Relance => CategorieDesabonnement.Relance,
            Rappels => CategorieDesabonnement.Rappels,

            // UN COURRIEL CRÉÉ DEPUIS L'ÉCRAN EST, PAR DÉFAUT, UNE INFORMATION —
            // décision de Min's, le 20/11/2026 : il part à TOUTE sa cible, sans
            // filtre de consentement ni lien de désinscription, comme le
            // « Message de diffusion ». Sa case « Promotion » cochée en fait une
            // offre : voir la surcharge `Categorie(code, promotion)`.
            _ => null,
        };

        /// <summary>
        /// La catégorie d'un courriel automatique, case « Promotion » comprise (20/11/2026) : un courriel créé depuis
        /// l'écran (sans code) dont la case est cochée est une OFFRE — catégorie commerciale, aux seuls parents de la
        /// cible qui ont accepté les offres, avec le lien pour se désinscrire. La case est sans effet sur un courriel
        /// relié à un code (bilans, fin d'essai, avis, relances, rappels) : il garde sa catégorie.
        /// </summary>
        public static string? Categorie(string? code, bool promotion) =>
            code is null && promotion ? CategorieDesabonnement.Diffusion : Categorie(code);

        /// <summary>Un courriel créé depuis l'écran (sans code) : le seul à porter la case « Promotion ».</summary>
        public static bool PorteCasePromotion(string? code) => code is null;
    }

    /// <summary>
    /// À QUI PART UN COURRIEL AUTOMATIQUE PROGRAMMÉ PAR CIBLE — Camara, le
    /// 17/10/2026 : une liste à choisir dans la programmation. Les adresses
    /// bannies et les parents désabonnés de la catégorie restent exclus.
    /// </summary>
    public static class CibleEnvoi
    {
        public const string Tous = "tous";
        public const string Abonnes = "abonnes";
        public const string Essai = "essai";
        public const string SansFormule = "sans_formule";
        public const string Nouveaux = "nouveaux";
        public const string Inactifs = "inactifs";

        // Camara, le 04/12/2026 : les mêmes groupes que la diffusion de masse (`SegmentDiffusion`), mêmes codes.
        public const string PaiementRefuse = "paiement_refuse";
        public const string SansEnfant = "sans_enfant";

        /// <summary>« Inscrits depuis moins de 30 jours ».</summary>
        public const int JoursNouveaux = 30;

        /// <summary>« Sans activité depuis 14 jours ».</summary>
        public const int JoursInactifs = 14;

        /// <summary>Dans l'ordre de la liste déroulante.</summary>
        public static readonly IReadOnlyList<(string Code, string Libelle)> Options =
        [
            (Tous, "Tous les parents"),
            (Abonnes, "Les abonnés (formule payante en cours)"),
            (Essai, "Les parents en période d’essai"),
            (SansFormule, "Les parents sans formule"),
            (Nouveaux, $"Les inscrits depuis moins de {JoursNouveaux} jours"),
            (Inactifs, $"Les parents dont aucun enfant n’a d’activité depuis {JoursInactifs} jours"),
            (PaiementRefuse, "Les parents qui ont eu un paiement refusé"),
            (SansEnfant, "Les parents qui n’ont créé aucun enfant"),
        ];

        public static bool EstConnue(string? cible) => Options.Any(o => o.Code == cible);

        public static string Libelle(string? cible) =>
            Options.FirstOrDefault(o => o.Code == cible).Libelle ?? "—";
    }

    /// <summary>Les catégories dont un parent peut se désabonner.</summary>
    public static class CategorieDesabonnement
    {
        public const string Avis = "avis";
        public const string Relance = "relance";
        public const string Rappels = "rappels";
        public const string Diffusion = "diffusion";

        public static bool EstConnue(string? categorie) => categorie is Avis or Relance or Rappels or Diffusion;

        /// <summary>
        /// LES OFFRES ET NOUVEAUTÉS : LA SEULE CATÉGORIE COMMERCIALE — Min's, le 19/11/2026 (art. L34-5 CPCE, RGPD).
        ///
        /// Ce qui part avec la case « Promotion » cochée (message de diffusion `ModeDiffusion.Offres`, courriel programmé
        /// créé depuis l'écran, envoi à un parent) est de la prospection : seulement aux parents qui ont CONSENTI
        /// (`Parent.OffresEmail`), et se désabonner de cette catégorie, c'est retirer ce consentement (la date du retrait
        /// est gardée). Case décochée (par défaut), c'est de l'information, à tous (décision de Min's, 20/11/2026). Les
        /// autres catégories (avis, relances, rappels) restent sur le simple désabonnement ; les bilans et les messages
        /// sur le compte ne changent pas.
        /// </summary>
        public static bool EstCommerciale(string? categorie) => categorie == Diffusion;

        /// <summary>Ce que la page de désabonnement dit en toutes lettres.</summary>
        public static string Libelle(string categorie) => categorie switch
        {
            Avis => "les demandes d’avis",
            Relance => "les relances",
            Rappels => "les rappels",
            Diffusion => "les offres et nouveautés de Mimia",
            _ => "ces messages",
        };
    }

    /// <summary>
    /// LES DEUX FAÇONS D'ENVOYER UN « MESSAGE DE DIFFUSION » — décision finale de Min's, le 20/11/2026 : « mets un
    /// bouton à cocher promotion : quand il est coché, ça envoie uniquement aux personnes ayant accepté. Comme ça on
    /// garde la même structure que maintenant. »
    ///
    /// `Information` (case « Promotion » décochée, par défaut) : à TOUS les parents joignables (adresse présente, non
    /// bannie), qu'ils aient accepté les offres ou non, sans lien de désinscription commercial.
    ///
    /// `Offres` (case « Promotion » cochée) : de la prospection (art. L34-5 CPCE, RGPD), aux SEULS parents qui ont
    /// consenti aux offres par e-mail, avec le lien de désinscription signé, le pied commercial et les en-têtes
    /// `List-Unsubscribe`. C'est ainsi que partent les promotions (Black Friday…).
    /// </summary>
    public static class ModeDiffusion
    {
        public const string Information = "information";
        public const string Offres = "offres";

        /// <summary>Le mode demandé, normalisé : absent → `Information` (le message de diffusion) ; inconnu → null (refus).</summary>
        public static string? Lire(string? mode)
        {
            if (string.IsNullOrWhiteSpace(mode)) return Information;

            var normalise = mode.Trim().ToLowerInvariant();
            return normalise is Information or Offres ? normalise : null;
        }
    }

    /// <summary>
    /// LES GROUPES DE PARENTS D'UNE DIFFUSION DE MASSE — Camara, le 04/12/2026 : « je veux pouvoir sélectionner un type
    /// de parents ». Plusieurs groupes cochés : un parent reçoit le message s'il est dans AU MOINS UN d'entre eux (une
    /// adresse ne reçoit qu'un courriel). AUCUN groupe coché : tous les parents, comme avant. La case « Promotion »
    /// s'applique PAR-DESSUS : parmi eux, seuls ceux qui ont accepté les offres.
    /// </summary>
    public static class SegmentDiffusion
    {
        /// <summary>« formule:SOLO » : une formule payante en cours (active ou en pause), par code d'offre.</summary>
        public const string PrefixeFormule = "formule:";

        public const string Essai = "essai";
        public const string EssaiNonCommence = "essai_non_commence";

        /// <summary>« En période d'essai » ET au moins une séance faite (Camara, 04/12/2026).</summary>
        public const string EssaiEntame = "essai_entame";

        /// <summary>Essai fini (date passée, minutes épuisées ou clos) et aucune formule payante en cours (Camara, 04/12/2026).</summary>
        public const string EssaiTermine = "essai_termine";
        public const string SansEnfant = "sans_enfant";
        public const string PaiementRefuse = "paiement_refuse";
        public const string Inactifs = "inactifs";

        /// <summary>« Aucun enfant venu depuis 14 jours ».</summary>
        public const int JoursInactifs = 14;

        /// <summary>Les groupes fixes, dans l'ordre de l'écran (les formules viennent avant, lues dans les offres).</summary>
        public static readonly IReadOnlyList<(string Code, string Libelle)> Fixes =
        [
            (Essai, "En période d’essai"),
            (EssaiNonCommence, "Essai pas encore commencé"),
            (EssaiEntame, "Essai entamé"),
            (EssaiTermine, "Essai terminé"),
            (SansEnfant, "Aucun enfant créé"),
            (PaiementRefuse, "Paiement refusé"),
            (Inactifs, $"Enfant pas venu depuis {JoursInactifs} jours ou plus"),
        ];

        /// <summary>Le code d'offre d'un groupe « formule:… », sinon null.</summary>
        public static string? CodeFormule(string? segment) =>
            segment is not null && segment.StartsWith(PrefixeFormule, StringComparison.Ordinal) && segment.Length > PrefixeFormule.Length
                ? segment[PrefixeFormule.Length..]
                : null;

        /// <summary>« a,b,c » → liste normalisée, sans doublon ni vide.</summary>
        public static IReadOnlyList<string> Lire(string? segments) =>
            string.IsNullOrWhiteSpace(segments)
                ? []
                : segments.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(s => CodeFormule(s) is { } code ? PrefixeFormule + code.ToUpperInvariant() : s.ToLowerInvariant())
                    .Distinct()
                    .ToList();
    }

    /// <summary>Un groupe de parents tel que l'écran le montre : son code, son nom et combien il en compte.</summary>
    public record GroupeDiffusion(string Code, string Libelle, int Nombre);

    public static class StatutEnvoiAutomatique
    {
        /// <summary>Écrit avant d'envoyer : la place est prise, même si l'envoi échoue.</summary>
        public const string Reserve = "Reserve";
        public const string Envoye = "Envoye";
        public const string Echec = "Echec";
    }

    /// <summary>Un parent à qui un courriel automatique doit partir.</summary>
    public record DestinataireAutomatique(
        int ParentId,
        string Mail,
        string? Prenom,
        int? AbonnementId = null,
        DateTime? DateFinEssai = null);
}
