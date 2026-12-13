namespace SchoolWebApp.Dal.Entities
{
    /// <summary>
    /// Compte racine côté métier. Miroir local de l'utilisateur ASP.NET Identity
    /// qui vit dans SCHOOL_Identity_Database : on ne duplique pas les credentials,
    /// seulement le lien (IdentityUserId) et ce dont l'API a besoin.
    /// </summary>
    public partial class Parent
    {
        public int Id { get; set; }

        /// <summary>
        /// Clé de l'utilisateur dans le serveur d'identité (claim `sub` du JWT).
        /// Non-nullable : un parent sans identité est une donnée corrompue.
        /// </summary>
        public string IdentityUserId { get; set; } = string.Empty;

        public string? Prenom { get; set; }

        public string? Nom { get; set; }

        public string? Mail { get; set; }

        /// <summary>
        /// Le client correspondant chez Stripe (`cus_…`).
        ///
        /// POURQUOI SUR LE PARENT ET NON SUR L'ABONNEMENT
        /// ---------------------------------------------
        /// Un parent résilie, puis revient six mois plus tard : c'est un
        /// nouvel abonnement, mais le même client — mêmes factures, même
        /// carte enregistrée, même historique. Rattacher le client à
        /// l'abonnement en créerait un deuxième chez Stripe, et le parent
        /// perdrait ses moyens de paiement en même temps que ses factures.
        ///
        /// C'est aussi ce qui rend les webhooks exploitables : un événement
        /// Stripe ne connaît pas nos identifiants, il ne cite que le client
        /// et l'abonnement. Sans cette colonne, un paiement qui arrive ne
        /// peut être rattaché à personne.
        /// </summary>
        public string? StripeClientId { get; set; }

        public DateTime DateCreation { get; set; }

        /// <summary>
        /// La dernière venue du PARENT sur le site.
        ///
        /// À ne pas confondre avec DerniereActivite, qui vit sur l'élève :
        /// celle-là dit quand l'ENFANT a travaillé. Les deux ensemble racontent
        /// des choses opposées — un enfant assidu dont le parent n'ouvre plus
        /// rien depuis deux mois est un désabonnement qui se prépare, et rien
        /// ne le montrait.
        ///
        /// Nulle tant que le parent n'est pas revenu depuis l'ajout de la
        /// colonne : on n'invente pas un passé qu'on n'a pas mesuré.
        /// </summary>
        public DateTime? DerniereConnexion { get; set; }

        /// <summary>
        /// Ce parent a-t-il reçu le droit d administrer ?
        ///
        /// Accordé et retiré par le SUPER-administrateur seul. Celui-ci n est
        /// pas ici : il vient de la configuration, et reste donc hors de portée
        /// de l interface — une fausse manœuvre ne peut pas fermer la maison.
        /// </summary>
        public bool EstAdministrateur { get; set; }

        /// <summary>
        /// Les sections du tableau de bord ouvertes à cet administrateur, séparées
        /// par des virgules — `stats,parents,idees`.
        ///
        /// NULL VEUT DIRE AUCUNE, et c'est le défaut voulu : un compte qu'on
        /// vient de passer administrateur ne voit RIEN tant que le
        /// super-administrateur n'a rien coché. On donne ce qu'on veut donner ; on
        /// n'enlève pas ce qu'on aurait oublié d'enlever.
        ///
        /// SANS EFFET SUR LE SUPER-ADMINISTRATEUR, qui voit tout : ses droits ne
        /// sont écrits nulle part parce que lui seul pourrait se les rendre.
        ///
        /// Voir <c>OngletsAdmin</c> pour la lecture et les clés connues.
        /// </summary>
        public string? OngletsAdmin { get; set; }

        /// <summary>
        /// LE RÔLE DU COMPTE (17/10/2026) — voir <c>RoleUtilisateur</c>. Null vaut
        /// « Utilisateur ». Depuis les rôles, les droits viennent du RÔLE et
        /// <c>EstAdministrateur</c> en est tenu à jour à chaque attribution :
        /// le serveur d'identité continue de le lire tel quel. <c>OngletsAdmin</c>
        /// n'est plus lu (gardé pour la reprise des droits d'avant les rôles).
        /// </summary>
        public int? RoleId { get; set; }

        public virtual RoleUtilisateur? Role { get; set; }

        /// <summary>
        /// Le modèle de signature de ses courriels (17/10/2026) ; null = le
        /// modèle par défaut. Voir <c>SignatureMail</c>.
        /// </summary>
        public int? SignatureMailId { get; set; }

        public virtual SignatureMail? SignatureMail { get; set; }

        /// <summary>
        /// Ce parent a-t-il le droit d'enregistrer un enfant de plus ?
        ///
        /// VRAI PAR DÉFAUT : c'est l'état normal. On le retire à un compte
        /// précis, on ne l'accorde pas un par un.
        ///
        /// CE N'EST PAS LA CAPACITÉ DE LA FORMULE, qui est une autre limite et
        /// vit ailleurs (`IAbonnementRepository.CapaciteAsync`). Celle-ci dit
        /// combien la formule COUVRE ; celle-là dit si on autorise ce parent à
        /// s'en servir. Les deux se vérifient, et le refus ne dit pas la même
        /// chose dans les deux cas.
        /// </summary>
        public bool PeutAjouterEnfant { get; set; } = true;

        /// <summary>
        /// L'ESPACE PARENT ET SES FICHES DE RÉVISION (16/10/2026) — coché dans
        /// Admin › Parents. FAUX PAR DÉFAUT : on l'accorde un par un. Le
        /// super-administrateur l'a toujours (sa configuration, pas cette colonne).
        /// Un administrateur doit l'avoir coché, comme tout le monde ; il n'a
        /// alors ni plafond d'import ni quota, les autres puisent dans les crédits
        /// achetés par la famille.
        /// </summary>
        public bool PeutCreerFiches { get; set; }

        /// <summary>
        /// LE TUTORIEL (02/11/2026) : vide tant que ce parent ne l'a pas vu. Il se
        /// lance une seule fois, à sa première visite sur la page d'un enfant ;
        /// le bouton « Voir le tuto » le rejoue sans toucher à cette date.
        /// </summary>
        public DateTime? TutorielVuLe { get; set; }

        /// <summary>
        /// LE TUTORIEL DE LA FICHE (08/11/2026) : vide tant que ce parent ne l'a pas vu. Il se lance une seule fois, quand il
        /// ouvre la fiche d'un enfant qui a déjà suivi un cours.
        /// </summary>
        public DateTime? TutorielFicheVuLe { get; set; }

        /// <summary>
        /// LE TUTORIEL DE « VOS ENFANTS » (17/11/2026) : vide tant que ce parent ne l'a pas vu. Il se lance une seule fois,
        /// quand la page montre au moins un enfant.
        /// </summary>
        public DateTime? TutorielEnfantsVuLe { get; set; }

        /// <summary>
        /// LES CONDITIONS GÉNÉRALES (08/11/2026) : la dernière version acceptée et sa date, la trace de son accord. Voir
        /// ConditionsEnVigueur.
        /// </summary>
        public string? ConditionsVersion { get; set; }

        public DateTime? ConditionsAccepteesLe { get; set; }

        /// <summary>
        /// LES OFFRES ET NOUVEAUTÉS PAR EMAIL (19/11/2026) : le consentement à la prospection (art. L34-5 CPCE, RGPD), séparé
        /// des conditions générales. Faux pour tous les comptes existants : seul le parent le donne, en cochant lui-même la
        /// case. Les deux dates sont la preuve : quand il l'a donné, et quand il l'a retiré (vide s'il ne l'a jamais retiré).
        /// </summary>
        public bool OffresEmail { get; set; }

        public DateTime? OffresEmailConsentiLe { get; set; }

        public DateTime? OffresEmailRetireLe { get; set; }

        /// <summary>
        /// Où a eu lieu le dernier geste (consentement ou retrait) : voir `SourceConsentement`. Tout l'historique est dans
        /// `JournalConsentementOffres` (19/11/2026, retour d'Omar).
        /// </summary>
        public string? OffresEmailSource { get; set; }

        /// <summary>
        /// LES DEUX ADRESSES EN COPIE (Camara, 13/12/2026) : jusqu'à deux adresses de plus, qui REÇOIVENT tous les courriels de
        /// l'API adressés au compte (voir <c>ServiceEmailCopies</c>) en plus de <see cref="Mail"/>. Elles ne
        /// servent JAMAIS à se connecter : le serveur d'identité ne les connaît pas. Modifiables par le parent (Mon compte)
        /// et par l'admin (fiche du parent). Voir <c>AdressesCopie</c>.
        /// </summary>
        public string? MailCopie1 { get; set; }

        public string? MailCopie2 { get; set; }

        public virtual ICollection<Eleve> Eleves { get; set; } = new List<Eleve>();

        public virtual ICollection<Abonnement> Abonnements { get; set; } = new List<Abonnement>();

        public virtual ICollection<Signalement> Signalements { get; set; } = new List<Signalement>();
    }
}
