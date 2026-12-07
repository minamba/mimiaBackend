namespace SchoolWebApp.Dal.Entities
{
    /// <summary>
    /// Profil enfant rattaché à un compte parent. Ce n'est pas un compte :
    /// l'enfant n'a pas de credentials propres, il est sélectionné après
    /// la connexion du parent.
    /// </summary>
    public partial class Eleve
    {
        public int Id { get; set; }

        public int ParentId { get; set; }

        /// <summary>Pilote le contenu : programme, exercices, compétences attendues.</summary>
        public int NiveauScolaireId { get; set; }

        /// <summary>
        /// Détermine la zone de vacances scolaires de l'enfant. Nullable :
        /// les profils existants n'en ont pas, et le calendrier se dégrade
        /// simplement — pas de vacances affichées — tant qu'elle n'est pas
        /// renseignée.
        /// </summary>
        public int? AcademieId { get; set; }

        /// <summary>
        /// Quand l enfant a regardé sa carte de progression pour la dernière
        /// fois. Nulle tant qu il ne l a jamais ouverte.
        ///
        /// C EST LA FRONTIÈRE QUI REND LA RÉCOMPENSE POSSIBLE. La maîtrise est
        /// recalculée par un observateur qui tourne APRÈS la séance : on ne
        /// peut donc rien célébrer pendant le cours. Cette date dit ce qui a
        /// été acquis depuis la dernière visite — c est-à-dire ce qui mérite
        /// d être annoncé.
        /// </summary>
        public DateTime? ProgressionVueLe { get; set; }

        public string? Prenom { get; set; }

        /// <summary>Administratif : sert à distinguer deux homonymes côté admin.</summary>
        public string? Nom { get; set; }

        /// <summary>
        /// Pilote le ton et l'interface (vocabulaire, longueur des réponses).
        /// Volontairement indépendant du niveau scolaire.
        /// </summary>
        public int Age { get; set; }

        /// <summary>
        /// Pilote uniquement les accords grammaticaux du professeur. Stocké en
        /// entier : 0 = non précisé, ce qui laisse les profils antérieurs valides.
        /// </summary>
        public Domain.Models.Sexe Sexe { get; set; }

        /// <summary>
        /// L'AVATAR CHOISI PAR LE PARENT (16/11/2026) — un code du catalogue du front, par exemple
        /// « cp-ce1-asie-garcon-courts » (les images vivent dans le front, assets/avatars-enfants). Null : aucun choix,
        /// l'écran montre l'avatar par défaut de sa tranche d'âge et de son sexe. Facultatif à la création.
        /// </summary>
        public string? Avatar { get; set; }

        public DateTime DateCreation { get; set; }

        public DateTime? DerniereActivite { get; set; }

        /// <summary>
        /// Quand le parent a retiré ce profil, ou null s'il est actif.
        ///
        /// Le profil disparaît des listes et LIBÈRE SA PLACE dans la formule,
        /// mais garde tout son historique — conversations, évaluations, fiches,
        /// maîtrise des compétences. C'est ce que veut le parent qui bascule
        /// d'un enfant à l'autre, et c'est réversible.
        ///
        /// La ligne n'est jamais retirée de la base : les consommations
        /// pointent dessus, et les effacer rendrait au pot les heures déjà
        /// utilisées.
        /// </summary>
        public DateTime? ArchiveLe { get; set; }

        /// <summary>
        /// LA PART DU FORFAIT CHOISIE PAR LE PARENT (Camara, 07/12/2026) : un POIDS, en minutes telles que le parent les a
        /// réparties. La part réelle de l'enfant = pot du mois (recharges comprises) x poids / somme des poids de la
        /// fratrie — elle suit donc une recharge ou un changement de formule sans que le parent ait à tout refaire.
        /// Null pour toute la fratrie : répartition par défaut (tout au même enfant s'il est seul, parts égales sinon).
        /// </summary>
        public int? PoidsRepartition { get; set; }

        /// <summary>
        /// Quand les données personnelles ont été effacées, ou null.
        ///
        /// L'autre geste, celui du droit à l'effacement : l'identité est
        /// vidée et l'historique pédagogique supprimé, définitivement. La ligne
        /// subsiste sans rien de personnel, uniquement pour ancrer le registre
        /// de consommation — de la comptabilité d'abonnement, pas une donnée de
        /// l'enfant.
        ///
        /// Un profil anonymisé ne se restaure pas : il n'y a plus rien à
        /// restaurer.
        /// </summary>
        public DateTime? AnonymiseLe { get; set; }

        /// <summary>
        /// Le code que l'enfant tape sur mimia.fr pour entrer dans ses cours.
        ///
        /// STOCKÉ EN CLAIR, ET C'EST UNE DÉCISION
        /// -------------------------------------
        /// Le parent doit pouvoir le RELIRE : un enfant l'oublie, le perd, ou
        /// se déconnecte. Un hachage ne se relit pas — c'est son intérêt — donc
        /// il faudrait en régénérer un à chaque oubli, et redonner le nouveau à
        /// l'enfant. Ingérable pour un CE1.
        ///
        /// Ce qui rend ce choix proportionné : ce code n'ouvre QUE les cours de
        /// cet enfant. Pas la facturation, pas ses frères et sœurs, pas le
        /// compte du parent. Une fuite de base donnerait accès aux leçons d'un
        /// enfant, pas au foyer.
        ///
        /// En contrepartie, la limitation des tentatives compte davantage : on
        /// ne peut pas s'appuyer sur la lenteur d'un hachage pour freiner qui
        /// essaierait des codes au hasard.
        /// </summary>
        public string? CodeAcces { get; set; }

        /// <summary>
        /// Quand le parent a coupé l'accès de cet enfant. Null s'il est ouvert.
        ///
        /// Une DATE et non un booléen : savoir DEPUIS QUAND l'accès est coupé
        /// répond à la seule question qu'on se pose ensuite — « c'est moi qui
        /// ai fait ça la semaine dernière, ou ça vient de bugger ? ».
        /// </summary>
        public DateTime? AccesSuspenduLe { get; set; }

        /// <summary>
        /// L'espagnol en LV2 — un choix de la famille, que la classe ne dit pas.
        /// Il n'ouvre la matière que dans les classes où une LV2 existe : voir
        /// `VoiesScolaires.AUneLv2`.
        /// </summary>
        public bool Lv2Espagnol { get; set; }

        /// <summary>
        /// Les spécialités de la voie générale cochées par la famille, codes
        /// séparés par « ; ». Voir `VoiesScolaires.SpecialitesGenerales`.
        /// </summary>
        public string? Specialites { get; set; }

        /// <summary>
        /// L'ÉTABLISSEMENT DE L'ÉLÈVE, choisi par le parent dans l'Annuaire de
        /// l'éducation (11/10/2026), pour la conseillère d'orientation : son lycée
        /// donne son offre réelle ; son collège, ou son lycée, donne les lycées
        /// proches. Code UAI, nom, commune et position.
        /// </summary>
        public string? EtablissementUai { get; set; }

        public string? EtablissementLibelle { get; set; }

        public string? EtablissementCommune { get; set; }

        public double? EtablissementLatitude { get; set; }

        public double? EtablissementLongitude { get; set; }

        /// <summary>
        /// LES BESOINS PARTICULIERS (11/10/2026), cochés par le parent : codes
        /// séparés par « ; » (DYSLEXIE, DYSCALCULIE, TDAH). Donnée de santé :
        /// voir `BesoinsParticuliers`.
        /// </summary>
        public string? BesoinsParticuliers { get; set; }

        /// <summary>La date de la coche : la preuve de l'accord du parent.</summary>
        public DateTime? BesoinsAccordLe { get; set; }

        /// <summary>L'écran adapté (lecture aérée, calme) : allumé d'office, le parent peut le couper.</summary>
        public bool EcranAdapte { get; set; } = true;

        /// <summary>
        /// LE PROJET D'ORIENTATION (11/10/2026), noté par la conseillère avec
        /// l'accord de l'élève : le but, ce qui compte matière par matière (JSON),
        /// et sa date. Un seul, le plus récent. Voir `ProjetOrientation`.
        /// </summary>
        public string? ProjetObjectif { get; set; }

        public string? ProjetMatieres { get; set; }

        public DateTime? ProjetLe { get; set; }

        public virtual Parent? Parent { get; set; }

        public virtual NiveauScolaire? NiveauScolaire { get; set; }

        public virtual Academie? Academie { get; set; }

        public virtual ICollection<MaitriseEleve> Maitrises { get; set; } = new List<MaitriseEleve>();

        public virtual ICollection<Conversation> Conversations { get; set; } = new List<Conversation>();

        public virtual ICollection<Evaluation> Evaluations { get; set; } = new List<Evaluation>();

        public virtual ICollection<RapportSeance> Rapports { get; set; } = new List<RapportSeance>();

        public virtual ICollection<FicheRevision> Fiches { get; set; } = new List<FicheRevision>();

        public virtual ICollection<Dictee> Dictees { get; set; } = new List<Dictee>();

        public virtual ICollection<ComprehensionOrale> ComprehensionsOrales { get; set; } = new List<ComprehensionOrale>();

        /// <summary>
        /// Les expressions écrites et orales, ajoutées le 24/09/2026 pour que
        /// la fiche de l'élève puisse les rattacher à la séance qui les a
        /// produites — comme elle le fait déjà pour les dictées.
        ///
        /// ELLES N'AVAIENT PAS DE COLLECTION INVERSE, et c'était assumé : on
        /// part toujours de l'élève ET de la matière, jamais de l'élève seul.
        /// Le rapprochement d'un rapport à son document, lui, se fait dans une
        /// sous-requête corrélée depuis le rapport — il lui faut donc un
        /// chemin de navigation depuis l'élève, exactement comme Dictees.
        ///
        /// AUCUN CHANGEMENT DE SCHÉMA : la clé étrangère existe déjà en base
        /// (eleve_id), seule la navigation inverse est déclarée. Rien à
        /// migrer.
        /// </summary>
        public virtual ICollection<ExpressionEcrite> ExpressionsEcrites { get; set; } = new List<ExpressionEcrite>();

        public virtual ICollection<ExpressionOrale> ExpressionsOrales { get; set; } = new List<ExpressionOrale>();

        public virtual ICollection<EvaluationPrevue> EvaluationsPrevues { get; set; } = new List<EvaluationPrevue>();

        public virtual ICollection<ControleScolaire> ControlesScolaires { get; set; } = new List<ControleScolaire>();

        public virtual ICollection<ConsommationEleve> Consommations { get; set; } = new List<ConsommationEleve>();

        public virtual ICollection<Signalement> Signalements { get; set; } = new List<Signalement>();
    }
}
