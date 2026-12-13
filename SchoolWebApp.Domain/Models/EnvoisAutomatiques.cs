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
        /// L'ESSAI PAS ENCORE COMMENCÉ — Min's, le 07/12/2026 (Telegram 5236, « fais les 2 ») : J+1 à 18 h (Paris) après
        /// l'inscription, puis UNE relance à J+3, au parent en essai qui n'a encore fait aucun cours. Version A (au moins un
        /// enfant) et version B (aucun enfant) : les deux templates créés par Mins le 07/12, adoptés par leur marqueur
        /// (voir <see cref="RelanceEssaiNonCommence"/>). Interrupteur seul : l'heure est dans le code.
        /// </summary>
        public const string EssaiNonCommence = "ESSAI_NON_COMMENCE";
        public const string EssaiNonCommenceSansEnfant = "ESSAI_NON_COMMENCE_SANS_ENFANT";

        /// <summary>
        /// L'HEURE OFFERTE POUR UN AVIS — Min's, le 07/12/2026 (Telegram 5256) : au parent qui écrit son PREMIER avis, juste
        /// après le crédit automatique de 60 minutes. Sur un ÉVÉNEMENT (le dépôt de l'avis), une seule fois par parent.
        /// </summary>
        public const string AvisCadeau = "AVIS_CADEAU";

        /// <summary>
        /// LA DEMANDE D'AVIS APRÈS 1 H DE COURS — Min's, le 08/12/2026 (Telegram 5445/5447) : « Demande d'avis : 1 h offerte »,
        /// une seule fois, au parent dont les enfants ont fait ensemble 1 h de cours (temps réellement décompté). Passé par le
        /// planificateur (5 min), interrupteur seul ; catégorie « Demandes d'avis » (lien de désinscription). Voir
        /// <see cref="DemandeAvis1h"/>.
        /// </summary>
        public const string AvisDemande1h = "AVIS_DEMANDE_1H";

        /// <summary>
        /// LE 1ER COURS DE L'ESSAI — Min's, le 12/12/2026 (oui 6820) : le compte rendu 1 h après le 1er cours (version avec
        /// rapport de séance, version sans) et le rappel à l'heure choisie par le parent. Semés ÉTEINTS, textes provisoires :
        /// allumés seulement après le oui de Min's sur l'aperçu. Voir <see cref="PremierCoursEssai"/>.
        /// </summary>
        public const string CompteRenduPremierCours = "COMPTE_RENDU_1ER_COURS";
        public const string CompteRenduPremierCoursSansRapport = "COMPTE_RENDU_1ER_COURS_SANS_RAPPORT";
        public const string RappelPremierCours = "RAPPEL_1ER_COURS";

        /// <summary>
        /// L'ACCUEIL — Min's, le 13/12/2026 (oui 7231) : remplace le « Bienvenue sur Mimia » codé en dur du serveur
        /// d'identité. Envoyé par l'API (donc journalisé) ~10 min après la création de la fiche Parent, version choisie AU
        /// MOMENT DE L'ENVOI : sans enfant (0 enfant) ou avec enfant (au moins 1). Voir <see cref="Bienvenue"/>.
        /// </summary>
        public const string BienvenueSansEnfant = "BIENVENUE_SANS_ENFANT";
        public const string BienvenueAvecEnfant = "BIENVENUE_AVEC_ENFANT";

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
            code is Bilans or FinEssai or AvisEssai or AvisGeneral or PrelevementRefuse or ParrainageRecompense or EssaiTempsEpuise
                or EssaiNonCommence or EssaiNonCommenceSansEnfant or AvisCadeau or AvisDemande1h
                or CompteRenduPremierCours or CompteRenduPremierCoursSansRapport or RappelPremierCours
                or BienvenueSansEnfant or BienvenueAvecEnfant;

        /// <summary>
        /// PARTI SUR UN ÉVÉNEMENT, PAS À UNE HEURE (04/12/2026) : ni fréquence ni heure, un interrupteur seulement. Le
        /// planificateur ne le touche pas (`EnvoiGenerique` est faux).
        /// </summary>
        public static bool SurEvenement(string? code) => code is PrelevementRefuse or ParrainageRecompense or EssaiTempsEpuise
            or EssaiNonCommence or EssaiNonCommenceSansEnfant or AvisCadeau or AvisDemande1h
            or CompteRenduPremierCours or CompteRenduPremierCoursSansRapport or RappelPremierCours
            or BienvenueSansEnfant or BienvenueAvecEnfant;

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
            EssaiNonCommence => "Le parent en essai qui a ajouté au moins un enfant mais n’a fait aucun cours : le lendemain de l’inscription à 18 h, puis une relance 2 jours plus tard à 18 h (objet « " + RelanceEssaiNonCommence.ObjetRelanceAvecEnfant + " ») s’il n’a toujours rien fait. Jamais plus de 2 courriels de ce type, envois manuels compris. Sans les administrateurs, les comptes de test, les adresses bannies ni ceux qui se sont désabonnés d’un courriel.",
            EssaiNonCommenceSansEnfant => "Le parent en essai qui n’a ajouté aucun enfant et n’a fait aucun cours : le lendemain de l’inscription à 18 h, puis une relance 2 jours plus tard à 18 h (objet « " + RelanceEssaiNonCommence.ObjetRelanceSansEnfant + " ») s’il n’a toujours rien fait. Jamais plus de 2 courriels de ce type, envois manuels compris. Sans les administrateurs, les comptes de test, les adresses bannies ni ceux qui se sont désabonnés d’un courriel.",
            AvisCadeau => "Le parent qui écrit son tout premier avis, juste après l’ajout automatique d’1 heure offerte à son forfait. Une seule fois par parent : ni une modification de l’avis, ni un avis retiré puis réécrit ne renvoient de courriel. Aucun courriel si l’heure n’a pas pu être ajoutée (compte sans abonnement en cours).",
            AvisDemande1h => "Le parent dont les enfants ont fait, ensemble, 1 heure de cours (temps réellement décompté), une seule fois. Pas à celui qui a déjà écrit un avis ou reçu l’heure offerte, ni à celui qui a déjà reçu « Demande d’avis : 1 h offerte » à la main, ni sans période en cours. Sans les administrateurs, les comptes de test, les adresses bannies ni ceux qui se sont désabonnés des demandes d’avis. Les parents qui avaient déjà 1 h avant la mise en ligne sont marqués « antérieur » : rien ne leur part.",
            CompteRenduPremierCours => "Le parent en essai dont un enfant a fait son 1er cours, AVEC un rapport de séance : 1 heure après la fin du cours, s’il reste des minutes d’essai (moins de 30 minutes utilisées), entre 8 h et 21 h. Une seule fois par foyer (version avec ou sans rapport). Jamais le même jour qu’un autre courriel, sauf le rappel du 1er cours. Sans les administrateurs, les comptes de test ni les adresses bannies.",
            CompteRenduPremierCoursSansRapport => "Le parent en essai dont un enfant a fait son 1er cours SANS rapport de séance (séance trop courte) : 1 heure après la fin du cours, s’il reste des minutes d’essai, entre 8 h et 21 h. Les minutes restantes et une idée de 2e cours. Une seule fois par foyer (version avec ou sans rapport).",
            RappelPremierCours => "Le parent en essai qui a choisi l’heure du 1er cours sur « Vos enfants » : à cette heure-là (8 h – 21 h), une seule fois. Annulé si un cours a commencé entre-temps. La relance « essai pas encore commencé » du lendemain de l’inscription est alors décalée d’un jour.",
            BienvenueSansEnfant => "Le nouveau parent qui n’a encore ajouté AUCUN enfant, environ 10 minutes après la création de son compte (le nombre d’enfants est relu juste avant l’envoi). Une seule fois par parent, version avec ou sans enfant. Jamais si un autre courriel non transactionnel lui est parti dans les 24 heures (reporté au passage suivant, au plus 6 heures après l’inscription). Sans les administrateurs, les comptes de test ni les adresses bannies.",
            BienvenueAvecEnfant => "Le nouveau parent qui a déjà ajouté au moins un enfant, environ 10 minutes après la création de son compte (le nombre d’enfants est relu juste avant l’envoi). Une seule fois par parent, version avec ou sans enfant. Jamais si un autre courriel non transactionnel lui est parti dans les 24 heures (reporté au passage suivant, au plus 6 heures après l’inscription). Sans les administrateurs, les comptes de test ni les adresses bannies.",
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
            AvisEssai or AvisGeneral or AvisDemande1h => CategorieDesabonnement.Avis,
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

        /// <summary>
        /// LES CLASSES À EXAMEN — Min's, le 08/12/2026 (5777/5782) : « les parents dont les enfants sont dans des classes
        /// à examens ». Au moins un enfant (non archivé) dans la classe. Même règle que les examens blancs
        /// (`ExamenBlanc.TypeDe`) : la 3e et la 3e prépa-métiers (brevet), toutes les premières et toutes les terminales
        /// (générale, technologique et ses séries, professionnelle).
        /// SAUF la 1re professionnelle (décision du 08/12/2026, stratégie du mail examens) : elle n'a pas d'épreuve
        /// anticipée (pas de bac de français) → exclue de « classe à examen » et de « 1re ». La règle des examens
        /// blancs du site (`ExamenBlanc.TypeDe`) ne change pas : l'exclusion ne vaut que pour la diffusion.
        /// </summary>
        public const string ClasseExamen = "classe_examen";
        public const string ClasseExamen3e = "classe_examen_3e";
        public const string ClasseExamen1re = "classe_examen_1re";
        public const string ClasseExamenTerminale = "classe_examen_terminale";

        /// <summary>Les codes de niveau d'un groupe « classe à examen » : codes exacts de la 3e, préfixes des lycées.</summary>
        public static readonly string[] Niveaux3e = ["TROISIEME", "TROISIEME_PREPA"];
        public const string PrefixePremiere = "PREMIERE";
        public const string PrefixeTerminale = "TERMINALE";
        /// <summary>La 1re professionnelle : pas d'épreuve anticipée, hors des groupes « classe à examen » et « 1re ».</summary>
        public const string PremierePro = "PREMIERE_PRO";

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
            (ClasseExamen, "Enfant en classe à examen (3e, 1re, terminale)"),
            (ClasseExamen3e, "Enfant en 3e (brevet)"),
            (ClasseExamen1re, "Enfant en 1re (bac de français)"),
            (ClasseExamenTerminale, "Enfant en terminale (bac, bac pro)"),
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

        /// <summary>
        /// DÉJÀ AU-DELÀ DU SEUIL À LA MISE EN LIGNE (AVIS_DEMANDE_1H, 08/12/2026) : rien n'est parti, rien ne partira. Posé par
        /// la migration `AvisDemande1h` ; Min's leur écrit à la main.
        /// </summary>
        public const string Anterieur = "Anterieur";
    }

    /// <summary>
    /// LA DEMANDE D'AVIS APRÈS 1 H DE COURS — Min's, le 08/12/2026 (5445/5447), règles de Slimane et d'Othman :
    /// - seuil : 3 600 s EXACTES, cumulées sur tous les enfants et tous les abonnements (`ConsommationEleve`, la source du
    ///   décompte du compte) ;
    /// - une fois par parent, pour toujours (journal `EnvoiAutomatique`, clé `parent:{id}`) ;
    /// - catégorie « Demandes d'avis » : tous les parents (pas seulement ceux qui acceptent les offres), sauf désabonnés ;
    /// - jamais si un avis existe déjà, si l'heure offerte a déjà été donnée (`CadeauAvis`), si le modèle manuel
    ///   « Demande d'avis : 1 h offerte » est déjà parti à la main (`JournalMail`), ni sans période en cours (sinon
    ///   « l'heure est ajoutée tout de suite » serait faux).
    /// </summary>
    public static class DemandeAvis1h
    {
        public const int SeuilSecondes = 3600;

        /// <summary>Les noms possibles du modèle envoyé à la main (id 24 en ligne), apostrophe droite ou typographique.</summary>
        public static readonly IReadOnlyList<string> NomsModeleManuel =
            ["Demande d'avis : 1 h offerte", "Demande d’avis : 1 h offerte"];

        /// <summary>
        /// L'OBJET DU MODÈLE MANUEL (id 24 en ligne), écrit en dur le 13/12/2026 : Slimane va supprimer ce modèle, et son
        /// nom ne permettrait plus de retrouver son objet. Un parent qui l'a reçu à la main reste « déjà servi ».
        /// </summary>
        public const string ObjetModeleManuel = "Votre avis sur Mimia = 1 heure de cours offerte";

        /// <summary>
        /// LES COMPTES INTERNES / DE TEST (Othman, 08/12/2026 : parents 1, 3, 11, 30, 31, 84), en plus des adresses exclues
        /// de la relance. Remplaçable par `Courrier:AvisDemande1h:ParentsExclus`.
        /// </summary>
        public static readonly IReadOnlyList<int> ParentsExclusParDefaut = [1, 3, 11, 30, 31, 84];

        public static string Cle(int parentId) => $"parent:{parentId}";

        /// <summary>
        /// PLUS D'ESSAI APRÈS 3 ÉCHECS (Omar, 08/12/2026) : une adresse refusée à chaque fois par le serveur d'envoi n'est
        /// plus retentée (sinon une ligne « Echec » toutes les 5 min, sans fin).
        /// </summary>
        public const int EchecsMaximum = 3;

        /// <summary>Les domaines de test, écartés DANS la requête (avant la limite du lot), pas après.</summary>
        public const string DomaineTest1 = "@exemple.test";
        public const string DomaineTest2 = "@exemple.invalid";
        public const string DomaineTest3 = "@example.com";
        public const string DomaineTest4 = "@example.org";
    }

    /// <summary>
    /// LA RELANCE « ESSAI PAS ENCORE COMMENCÉ » — Min's, le 07/12/2026 (Telegram 5236). Les règles figées par le
    /// coordinateur, écrites ici une fois, sans base ni horloge (testables) :
    /// - J+1 à 18 h (Paris) après l'inscription : version A si au moins un enfant non archivé, sinon B ;
    /// - J+3 à 18 h : UNE relance, seulement si toujours aucun cours, au moins 2 jours après le premier courriel ;
    /// - puis plus rien : jamais plus de 2 courriels de ce type par parent, ENVOIS MANUELS COMPRIS (le journal des mails,
    ///   `JournalMail`, est la source de vérité : un envoi manuel du 07/12 compte comme le premier).
    /// RATTRAPAGE BORNÉ : un serveur arrêté à 18 h rattrape le premier courriel le lendemain (J+2) et la relance jusqu'à
    /// J+5 ; au-delà, rien — un parent inscrit depuis des semaines ne reçoit pas de relance tardive.
    /// </summary>
    public static class RelanceEssaiNonCommence
    {
        /// <summary>Les objets du premier courriel (templates de Mins, 07/12) et de la relance (objets « B » de Slimane).</summary>
        public const string ObjetPremierAvecEnfant = "Le 1er cours de votre enfant l’attend";
        public const string ObjetPremierSansEnfant = "Ajoutez votre enfant en deux minutes : son 1er cours l’attend";

        /// <summary>
        /// L'ANCIEN OBJET de la version B (« en 1 minute », jusqu'au 09/12/2026, oui de Min's 5938) : il reste compté comme
        /// « déjà reçu », sinon un parent qui l'a reçu ne serait plus reconnu et recevrait le courriel une deuxième fois.
        /// </summary>
        public const string ObjetPremierSansEnfantAvant0912 = "Ajoutez votre enfant en 1 minute : son 1er cours l’attend";
        public const string ObjetRelanceAvecEnfant = "Ses 30 minutes offertes sont toujours là";
        public const string ObjetRelanceSansEnfant = "Il ne manque plus que votre enfant";

        /// <summary>
        /// LES TEMPLATES À ADOPTER : créés depuis l'écran par Mins le 07/12 (sans code), reconnus par les liens de leur
        /// bouton (`utm_campaign=essai-non-commence` + `utm_content=avec-enfant` / `sans-enfant`). Adoptés une fois : ils
        /// reçoivent leur code et passent dans « Automatique », où leur interrupteur arrête l'envoi.
        /// </summary>
        public const string MarqueurCampagne = "utm_campaign=essai-non-commence";
        public const string MarqueurAvecEnfant = "utm_content=avec-enfant";
        public const string MarqueurSansEnfant = "utm_content=sans-enfant";

        /// <summary>Le plus de courriels de ce type qu'un parent puisse recevoir.</summary>
        public const int Maximum = 2;

        /// <summary>L'heure d'envoi (Paris) : de 18 h à 21 h, jamais plus tard le soir.</summary>
        public static readonly TimeSpan Debut = TimeSpan.FromHours(18);
        public static readonly TimeSpan Fin = TimeSpan.FromHours(21);

        /// <summary>Tous les objets qui comptent comme « déjà reçu » dans le journal des mails.</summary>
        public static readonly IReadOnlyList<string> Objets =
            [ObjetPremierAvecEnfant, ObjetPremierSansEnfant, ObjetPremierSansEnfantAvant0912, ObjetRelanceAvecEnfant, ObjetRelanceSansEnfant,
             ObjetManuelAvecEnfant, ObjetManuelSansEnfant];

        /// <summary>
        /// LES RELANCES ENVOYÉES À LA MAIN le 09/12/2026 (modèles manuels 30 et 31, audit du 13/12, oui 7231 point 5) : elles
        /// comptent comme « déjà reçu », sinon un parent récent qui les a reçues pourrait recevoir un 3e courriel. Écrites en
        /// dur : Slimane va supprimer ces modèles, leurs objets ne seront plus lisibles en base.
        /// </summary>
        public const string ObjetManuelAvecEnfant = "Un clic, et son 1er cours commence";
        public const string ObjetManuelSansEnfant = "Deux minutes, et votre enfant commence son 1er cours";

        public static bool DansLaFenetre(DateTime heureParis) =>
            heureParis.TimeOfDay >= Debut && heureParis.TimeOfDay < Fin;

        /// <summary>Le jour d'inscription le plus ancien encore concerné aujourd'hui (relance rattrapée jusqu'à J+5).</summary>
        public const int AgeMaxJours = 5;

        /// <summary>
        /// Ce qui part aujourd'hui : 0 rien, 1 le premier courriel, 2 la relance. Jours de Paris.
        /// </summary>
        public static int Etape(DateOnly aujourdhui, DateOnly inscription, int dejaRecus, DateOnly? dernierEnvoi)
        {
            var age = aujourdhui.DayNumber - inscription.DayNumber;

            if (dejaRecus <= 0) return age is 1 or 2 ? 1 : 0;

            if (dejaRecus == 1
                && age is >= 3 and <= AgeMaxJours
                && dernierEnvoi is { } dernier
                && aujourdhui.DayNumber - dernier.DayNumber >= 2)
            {
                return 2;
            }

            return 0;
        }

        public static string Code(bool avecEnfant) =>
            avecEnfant ? CodeModeleMail.EssaiNonCommence : CodeModeleMail.EssaiNonCommenceSansEnfant;

        public static string Marqueur(string code) =>
            code == CodeModeleMail.EssaiNonCommence ? MarqueurAvecEnfant : MarqueurSansEnfant;

        public static string ObjetRelance(bool avecEnfant) => avecEnfant ? ObjetRelanceAvecEnfant : ObjetRelanceSansEnfant;
    }

    /// <summary>
    /// L'ACCUEIL DU NOUVEAU PARENT — Min's, le 13/12/2026 (oui 7231, point 1) : « un parent qui a déjà créé son enfant ne
    /// doit pas recevoir "il ne manque plus que la création de votre enfant" ». Règles sans base ni horloge :
    /// - envoyé par l'API (journalisé) au moins <see cref="DelaiMinutes"/> minutes après la création de la fiche Parent ;
    /// - version lue AU MOMENT DE L'ENVOI : 0 enfant non archivé → sans enfant, sinon avec enfant ;
    /// - une seule fois par parent (journal `EnvoiAutomatique`, code <see cref="CodeJournal"/>, clé `parent:{id}`) ;
    /// - au-delà de <see cref="AgeMaxHeures"/> heures après l'inscription, plus rien (un accueil tardif n'a pas de sens, et
    ///   un serveur relancé ne doit pas accueillir des parents déjà installés).
    /// </summary>
    public static class Bienvenue
    {
        public const int DelaiMinutes = 10;
        public const int AgeMaxHeures = 6;

        /// <summary>Le code de réservation commun aux deux versions : un parent ne reçoit jamais les deux.</summary>
        public const string CodeJournal = "BIENVENUE";

        public static string Cle(int parentId) => $"parent:{parentId}";

        public static string Code(int nombreEnfants) =>
            nombreEnfants > 0 ? CodeModeleMail.BienvenueAvecEnfant : CodeModeleMail.BienvenueSansEnfant;
    }

    /// <summary>
    /// UN SEUL COURRIEL NON TRANSACTIONNEL PAR PARENT ET PAR 24 H GLISSANTES — Min's, le 13/12/2026 (oui 7231, point 3).
    /// Compté sur le journal des mails (`JournalMail`), qui voit tout ce qui part de l'API et, depuis le 13/12, de
    /// l'identité. Sont NON transactionnels : les courriels du gabarit « diffusion » (automatiques de l'écran, diffusions,
    /// envois manuels), SAUF ceux des modèles transactionnels (<see cref="CodesTransactionnels"/>), reconnus par le début de
    /// leur objet (avant la 1re variable). Tout le reste (confirmation d'adresse, mot de passe, bilans, quota,
    /// remboursement, signalements, prélèvement refusé, avis cadeau…) passe toujours et ne compte pas.
    /// </summary>
    public static class PlafondMarketing
    {
        public const int FenetreHeures = 24;

        /// <summary>Le gabarit commun des courriels de l'écran (automatiques, diffusions, envois à un parent).</summary>
        public const string GabaritDiffusion = "diffusion";

        /// <summary>
        /// Les modèles de l'écran qui sont des courriels de SERVICE : bilans, prélèvement refusé, avis cadeau (heure
        /// créditée), parrainage récompensé (réduction acquise) et essai épuisé (comme le quota).
        /// </summary>
        public static readonly IReadOnlyList<string> CodesTransactionnels =
        [
            CodeModeleMail.Bilans, CodeModeleMail.PrelevementRefuse, CodeModeleMail.AvisCadeau,
            CodeModeleMail.ParrainageRecompense, CodeModeleMail.EssaiTempsEpuise,
        ];

        /// <summary>Le début fixe d'un objet : jusqu'à sa 1re variable `{{…}}`, sans espaces autour.</summary>
        public static string PrefixeObjet(string? sujet)
        {
            var s = sujet ?? string.Empty;
            var i = s.IndexOf("{{", StringComparison.Ordinal);
            return (i >= 0 ? s[..i] : s).Trim();
        }

        /// <summary>
        /// Ce courriel du journal compte-t-il dans le plafond ? `prefixesTransactionnels` = <see cref="PrefixeObjet"/> des
        /// modèles transactionnels ; `prefixesIgnores` = objets à ne pas compter pour CET envoi (l'accueil pour la relance
        /// J+1, figée à 18 h par Min's).
        /// </summary>
        public static bool Compte(
            string? gabarit, string? sujet, IReadOnlyCollection<string> prefixesTransactionnels,
            IReadOnlyCollection<string>? prefixesIgnores = null)
        {
            if (!string.Equals(gabarit?.Trim(), GabaritDiffusion, StringComparison.OrdinalIgnoreCase)) return false;

            var objet = (sujet ?? string.Empty).Trim();
            bool Commence(string p) => p.Length >= 6 && objet.StartsWith(p, StringComparison.Ordinal);

            if (prefixesTransactionnels.Any(Commence)) return false;
            if (prefixesIgnores is not null && prefixesIgnores.Any(Commence)) return false;
            return true;
        }

        /// <summary>Le dernier courriel qui compte, ou null : un envoi n'est permis que si c'est null.</summary>
        public static DateTime? DernierQuiCompte(
            IEnumerable<(DateTime DateEnvoiUtc, string Gabarit, string Sujet)> recus, DateTime maintenantUtc,
            IReadOnlyCollection<string> prefixesTransactionnels, IReadOnlyCollection<string>? prefixesIgnores = null)
        {
            var depuis = maintenantUtc.AddHours(-FenetreHeures);
            return recus
                .Where(r => r.DateEnvoiUtc > depuis && r.DateEnvoiUtc <= maintenantUtc.AddMinutes(1))
                .Where(r => Compte(r.Gabarit, r.Sujet, prefixesTransactionnels, prefixesIgnores))
                .Select(r => (DateTime?)r.DateEnvoiUtc)
                .Max();
        }

        /// <summary>
        /// LES AVERTISSEMENTS DE L'ÉCRAN D'ENVOI (point 6) : pour chaque destinataire, « déjà reçu ce modèle » (même début
        /// d'objet, à n'importe quelle date) et « un courriel non transactionnel lui est déjà parti dans les 24 h ». Seuls les
        /// destinataires concernés sont rendus.
        /// </summary>
        public static IReadOnlyList<AvertissementEnvoi> Avertissements(
            IReadOnlyList<(int? ParentId, string Mail, string? Prenom)> destinataires, IReadOnlyList<MailRecu> recus,
            string? sujetModele, DateTime maintenantUtc, IReadOnlyCollection<string> prefixesTransactionnels)
        {
            var prefixe = PrefixeObjet(sujetModele);
            var avecPrefixe = prefixe.Length >= 6;
            var resultat = new List<AvertissementEnvoi>();

            foreach (var d in destinataires)
            {
                var siens = recus.Where(r =>
                        (d.ParentId is > 0 && r.ParentId == d.ParentId)
                        || string.Equals(r.Destinataire?.Trim(), d.Mail?.Trim(), StringComparison.OrdinalIgnoreCase))
                    .ToList();
                if (siens.Count == 0) continue;

                var modele = avecPrefixe
                    ? siens.Where(r => (r.Sujet ?? string.Empty).Trim().StartsWith(prefixe, StringComparison.Ordinal))
                        .Select(r => (DateTime?)r.DateEnvoiUtc).Max()
                    : null;

                var dernier = DernierQuiCompte(
                    siens.Select(r => (r.DateEnvoiUtc, r.Gabarit, r.Sujet)), maintenantUtc, prefixesTransactionnels);
                var sujetDernier = dernier is null ? null : siens.First(r => r.DateEnvoiUtc == dernier).Sujet;

                if (modele is null && dernier is null) continue;
                resultat.Add(new AvertissementEnvoi(d.ParentId, d.Mail ?? string.Empty, d.Prenom, modele, dernier, sujetDernier));
            }

            return resultat;
        }
    }

    /// <summary>
    /// L'AVERTISSEMENT DE L'ÉCRAN D'ENVOI (13/12/2026, oui 7231 point 6) : pour un destinataire, la date à laquelle il a
    /// déjà reçu ce modèle (même objet) et le dernier courriel non transactionnel des 24 h. Pas de blocage : l'admin
    /// décide (exclusion en un clic).
    /// </summary>
    public record AvertissementEnvoi(
        int? ParentId, string Mail, string? Prenom, DateTime? ModeleRecuLeUtc, DateTime? DernierMailLeUtc, string? DernierMailSujet);

    /// <summary>Une ligne du journal des mails, pour les avertissements de l'écran d'envoi.</summary>
    public record MailRecu(int? ParentId, string Destinataire, DateTime DateEnvoiUtc, string Gabarit, string Sujet);

    /// <summary>Un nouveau parent à accueillir, avec son nombre d'enfants lu au moment de la requête.</summary>
    public record CandidatBienvenue(int ParentId, string Mail, string? Prenom, DateTime InscritLeUtc, int NombreEnfants);

    /// <summary>Un parent en essai sans aucun cours, inscrit récemment, avec ce qu'il a déjà reçu de cette relance.</summary>
    public record CandidatEssaiNonCommence(
        int ParentId,
        string Mail,
        string? Prenom,
        DateTime InscritLeUtc,
        int NombreEnfants,
        int DejaRecus,
        DateTime? DernierEnvoiUtc);

    /// <summary>Un parent à qui un courriel automatique doit partir.</summary>
    public record DestinataireAutomatique(
        int ParentId,
        string Mail,
        string? Prenom,
        int? AbonnementId = null,
        DateTime? DateFinEssai = null);
}
