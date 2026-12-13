namespace SchoolWebApp.Domain.Models
{
    public enum Granularite
    {
        /// <summary>Découpage horaire — sert à détailler une seule journée.</summary>
        Heure,
        Jour,
        Semaine,
        Mois,
        Annee
    }

    /// <summary>Un point d'une série temporelle.</summary>
    /// <summary>
    /// Les abonnements sur une période : un stock et deux flux.
    ///
    /// POURQUOI LES TROIS VOYAGENT ENSEMBLE
    /// -----------------------------------
    /// Ils répondent à une seule question — « où en est le parc d'abonnés ? » —
    /// et se lisent l'un par rapport à l'autre. Trois routes séparées feraient
    /// trois allers-retours pour un seul écran, et ouvriraient la porte à des
    /// séries désynchronisées quand un filtre change.
    /// </summary>
    public class PointAbonnements
    {
        public DateTime Periode { get; set; }

        /// <summary>
        /// Abonnements en cours à la FIN de la période. Un stock, pas un flux :
        /// un abonnement compte dans toutes les périodes qu'il traverse.
        /// </summary>
        public int Actifs { get; set; }

        /// <summary>
        /// Abonnements COMMENCÉS pendant la période.
        ///
        /// Un flux, à ne pas confondre avec `Actifs` juste au-dessus. Les deux
        /// répondent à des questions différentes : celui-ci dit combien de
        /// familles sont arrivées, l'autre combien sont là. Un mois peut très
        /// bien en gagner cinq et en perdre six.
        /// </summary>
        public int Nouveaux { get; set; }

        /// <summary>
        /// Essais gratuits lancés pendant la période.
        ///
        /// SÉPARÉS DES ABONNEMENTS, ET C'EST UNE CORRECTION. Un essai crée une
        /// ligne d'abonnement comme une offre payante — même table, même
        /// mécanique. `Nouveaux` les comptait donc ensemble, et le graphique
        /// annonçait un abonnement là où personne n'avait rien payé.
        /// </summary>
        public int Essais { get; set; }

        /// <summary>Résiliations demandées pendant la période.</summary>
        public int Demandes { get; set; }

        /// <summary>Abonnements réellement arrivés à leur terme pendant la période.</summary>
        public int Arrets { get; set; }
    }

    /// <summary>
    /// Le tunnel : de la visite à l'abonnement payant.
    ///
    /// LES TROIS CHIFFRES NE SE COMPTENT PAS SUR LA MÊME FENÊTRE, et c'est
    /// voulu. Les visites et les essais sont datés dans la période ; la
    /// conversion, elle, est comptée QUAND QU'ELLE ARRIVE — un essai lancé
    /// lundi peut se transformer en abonnement le mois suivant.
    ///
    /// Les enfermer tous les trois dans la même fenêtre donnerait un taux
    /// toujours faux : nul sur la semaine en cours, faute de recul, et amputé
    /// sur les anciennes, faute de compter ce qui a suivi.
    /// </summary>
    public class Tunnel
    {
        /// <summary>Visiteurs uniques du site public sur la période.</summary>
        public int Visiteurs { get; set; }

        /// <summary>Essais gratuits lancés sur la période.</summary>
        public int Essais { get; set; }

        /// <summary>
        /// Parmi ces essais, combien ont pris une offre payante ENSUITE.
        /// Peut continuer d'augmenter après la période : c'est la nature d'un
        /// tunnel, pas un défaut de mesure.
        /// </summary>
        public int Convertis { get; set; }
    }

    public class PointSerie
    {
        /// <summary>Début de la période (lundi pour une semaine, 1er du mois, etc.).</summary>
        public DateTime Periode { get; set; }

        public int Valeur { get; set; }

        /// <summary>Total cumulé depuis l'origine — utile pour les inscriptions.</summary>
        public int Cumul { get; set; }
    }

    /// <summary>Chiffres de tête du tableau de bord.</summary>
    public class ResumeAdmin
    {
        public int NombreParents { get; set; }

        public int NombreEleves { get; set; }

        public int NombreConversations { get; set; }

        /// <summary>Messages de l'agent — une requête facturée chacun.</summary>
        public int NombreRequetes { get; set; }

        public int RequetesAujourdhui { get; set; }

        public int RequetesTrenteJours { get; set; }

        public long TokensEntree { get; set; }

        public long TokensSortie { get; set; }

        public long TokensCacheLecture { get; set; }
    }

    /// <summary>Ligne du tableau des comptes parents.</summary>
    /// <summary>
    /// Où en est le fichier clients, à cet instant.
    ///
    /// UN ÉTAT, PAS UNE PÉRIODE. Le bandeau du dessus compte ce qui s'est
    /// passé pendant une fenêtre ; celui-ci dit ce qui EST. « Trois familles
    /// en Solo mensuel » n'a pas de sens rapporté à une semaine — elles le
    /// sont aujourd'hui, un point c'est tout.
    ///
    /// LES CASES S'ADDITIONNENT, et c'est la propriété qui rend le bloc
    /// vérifiable : payants + essais + en pause + résiliés + jamais abonnés
    /// = total. Une répartition qui ne retombe pas sur son total est une
    /// répartition dans laquelle on ne peut pas avoir confiance — et les
    /// comptes en pause étaient exactement le genre de case qui disparaît
    /// quand on ne cherche que les abonnés actifs.
    /// </summary>
    public class RepartitionParents
    {
        /// <summary>Tous les comptes parents, sans exception.</summary>
        public int Total { get; set; }

        /// <summary>Un essai gratuit en cours.</summary>
        public int Essais { get; set; }

        /// <summary>
        /// Un abonnement offert par l'admin en cours (Camara, 10/12/2026) : ni
        /// payant ni essai, il a sa propre case et n'entre pas dans le tableau
        /// des formules.
        /// </summary>
        public int Offerts { get; set; }

        /// <summary>Abonnement suspendu pour un mois, à leur demande.</summary>
        public int EnPause { get; set; }

        /// <summary>
        /// Ont payé, puis sont partis : plus aucun abonnement en cours, mais
        /// au moins un abonnement payant derrière eux. C'est le chiffre des
        /// désinscrits — à distinguer de ceux qui ne se sont jamais abonnés.
        /// </summary>
        public int Resilies { get; set; }

        /// <summary>
        /// Inscrits, jamais abonnés — pas même à un essai. Ni clients ni
        /// perdus : des comptes ouverts et laissés là.
        /// </summary>
        public int JamaisAbonnes { get; set; }

        /// <summary>Une ligne par formule payante, du plus cher au moins cher.</summary>
        public List<LigneForfait> Forfaits { get; set; } = [];
    }

    /// <summary>Une formule, et comment elle se répartit entre les deux rythmes.</summary>
    public class LigneForfait
    {
        public string? Code { get; set; }

        public string? Libelle { get; set; }

        public int Mensuel { get; set; }

        public int Annuel { get; set; }

        public int Total => Mensuel + Annuel;
    }

    public class ParentAdmin
    {
        public int Id { get; set; }

        public string? Prenom { get; set; }

        public string? Nom { get; set; }

        /// <summary>
        /// L'adresse d'AFFICHAGE et d'ENVOI — bilans, relances, rappels.
        ///
        /// CE N'EST PAS L'IDENTIFIANT DE CONNEXION, et les deux peuvent
        /// différer : celui-là vit dans la base d'identité, sous
        /// `IdentityUserId`. Ils sont tenus d'accord par l'administration,
        /// mais un compte modifié avant le 23/09/2026 peut encore porter deux
        /// adresses distinctes — c'est le défaut qu'on a corrigé ce jour-là.
        /// </summary>
        public string? Mail { get; set; }

        /// <summary>
        /// LE `sub` DU COMPTE SUR LE SERVEUR D'IDENTITÉ — exposé le
        /// 23/09/2026, et uniquement à l'administration.
        ///
        /// POURQUOI IL A FALLU L'EXPOSER. Les trois actions d'identité —
        /// renommer, réinitialiser le mot de passe, supprimer — désignaient le
        /// compte PAR SON ADRESSE, faute de mieux : c'était le seul lien que
        /// l'administration avait entre les deux bases. Or l'adresse est
        /// justement ce qui peut diverger, et un compte désynchronisé devenait
        /// alors irréparable depuis l'écran : les trois routes répondaient 404,
        /// y compris celle qui aurait remis les choses d'aplomb. Le cas s'est
        /// produit sur un vrai compte.
        ///
        /// LE `sub`, LUI, NE BOUGE JAMAIS. C'est la seule clé sûre, et celle
        /// qui relie déjà la fiche à l'identité (`ParentService.GetOrCreate`).
        ///
        /// IL RESTE HORS DES AUTRES RÉPONSES. Ce n'est pas un secret — c'est un
        /// identifiant interne sans valeur pour qui n'a pas déjà les droits
        /// d'administration — mais rien d'autre n'en a l'usage, et une donnée
        /// qu'on ne publie pas est une donnée qu'on n'a pas à défendre.
        /// </summary>
        public string? IdentityUserId { get; set; }

        public DateTime DateCreation { get; set; }

        public int NombreEleves { get; set; }

        public int NombreRequetes { get; set; }

        public DateTime? DerniereActivite { get; set; }

        /// <summary>
        /// La dernière venue du PARENT, à distinguer de DerniereActivite juste
        /// au-dessus, qui est celle de ses ENFANTS.
        ///
        /// Les deux côte à côte disent ce qu'aucune ne dit seule : un enfant
        /// qui travaille tous les jours pendant que son parent n'ouvre plus
        /// rien depuis deux mois n'est pas un compte en bonne santé.
        /// </summary>
        public DateTime? DerniereConnexion { get; set; }

        /// <summary>
        /// Ce parent a-t-il le droit d'administrer ?
        ///
        /// Le super-administrateur, lui, n'apparaît pas ici : son rôle vient de
        /// la configuration et ne se lit pas dans cette table. C'est voulu —
        /// une colonne qui l'afficherait laisserait croire qu'on peut le
        /// décocher.
        /// </summary>
        public bool EstAdministrateur { get; set; }

        /// <summary>Ce parent peut-il enregistrer un enfant de plus ?</summary>
        public bool PeutAjouterEnfant { get; set; } = true;

        /// <summary>A-t-il le droit à l'espace parent et à ses fiches de révision (16/10/2026) ?</summary>
        public bool PeutCreerFiches { get; set; }

        /// <summary>
        /// L'état du compte, pour la colonne « État » de l'administration
        /// (16/10/2026) : une des clés de `EtatsCompte`.
        /// </summary>
        public string EtatCompte { get; set; } = EtatsCompte.Inactif;

        /// <summary>
        /// LE COURRIEL « PAIEMENT REFUSÉ » (Camara, 04/12/2026), sous l'état « Paiement refusé » ou « Suspendu » : vrai
        /// s'il est parti depuis le début de l'impayé (journal des courriels automatiques), faux sinon ; nul hors impayé.
        /// </summary>
        public bool? MailPaiementRefuseEnvoye { get; set; }

        /// <summary>Le rôle du compte (17/10/2026) ; null = « Utilisateur ».</summary>
        public int? RoleId { get; set; }

        public string? RoleNom { get; set; }

        /// <summary>
        /// Ce compte est-il celui du super-administrateur ?
        ///
        /// NE VIENT PAS DE LA BASE : il est calculé à la volée en comparant
        /// l'adresse à la configuration. Une colonne l'aurait rendu
        /// modifiable, donc perdable — et le rendre perdable est exactement
        /// ce contre quoi il protège.
        /// </summary>
        public bool EstSuperAdministrateur { get; set; }

        /// <summary>
        /// LA CONSOMMATION DE LA PÉRIODE EN COURS, ET POURQUOI ELLE COMPTE.
        ///
        /// Le prix d'une formule est calculé sur un pot d'heures. Tant qu'on
        /// ignore quelle PART de ce pot est réellement consommée, la marge est
        /// une hypothèse : au pot plein elle vaut la moitié de ce qu'elle vaut
        /// à moitié consommé. C'est le seul chiffre qui dise si une formule
        /// gagne ou perd de l'argent, et il ne se devine pas — une famille de
        /// quatre enfants n'épuise pas ses 1 440 minutes, mais de combien ?
        ///
        /// Nulles quand le parent n'a aucun abonnement actif : c'est un état
        /// normal — compte tout neuf, essai terminé, abonnement résilié — et
        /// zéro y serait un mensonge, il se lirait comme « n'utilise rien ».
        /// </summary>
        public string? Formule { get; set; }

        /// <summary>Les adresses en copie (13/12/2026) : reçoivent tous les courriels du compte, jamais la connexion.</summary>
        public string? MailCopie1 { get; set; }

        public string? MailCopie2 { get; set; }

        /// <summary>L'abonnement en cours a été offert par l'administration (13/11/2026).</summary>
        public bool AbonnementOffert { get; set; }

        /// <summary>Jusqu'à quand il est offert ; null s'il l'est sans fin (ou s'il n'est pas offert).</summary>
        public DateTime? OffertJusquau { get; set; }

        /// <summary>Pot de la période, recharges comprises. En minutes.</summary>
        public int? MinutesPot { get; set; }

        /// <summary>Ce qui en a été consommé, tous enfants confondus.</summary>
        public int? MinutesConsommees { get; set; }

        /// <summary>
        /// CE QUE CETTE FAMILLE A RÉELLEMENT COÛTÉ, EN DOLLARS.
        ///
        /// Calculé sur les jetons ENREGISTRÉS tour par tour, pas sur une
        /// moyenne : chaque message porte son entrée, sa sortie, ses lectures
        /// et écritures de cache, et le modèle qui les a produits. C'est donc
        /// une mesure, et le seul chiffre à mettre en face du prix payé.
        ///
        /// CE QU'IL COMPREND, ET CE QU'IL NE COMPREND PAS
        /// ----------------------------------------------
        /// Il comprend le dialogue — de loin le premier poste — et la synthèse
        /// vocale, ESTIMÉE d'après les minutes consommées : rien ne la mesure
        /// par famille, alors que le dialogue l'est. Les deux sont additionnés
        /// parce que c'est le total qui répond à « suis-je déficitaire », mais
        /// le détail reste lisible au survol.
        ///
        /// Il ne comprend pas les frais Stripe, qui pèsent sur l'encaissement
        /// et non sur l'usage.
        ///
        /// SUR TOUTE LA VIE DU COMPTE, pas sur la période en cours : c'est ce
        /// qu'on veut comparer à ce que la famille a payé depuis son
        /// inscription.
        /// </summary>
        public decimal? CoutDollars { get; set; }

        /// <summary>La part du coût qui vient du dialogue. Mesurée.</summary>
        public decimal? CoutDialogueDollars { get; set; }

        /// <summary>La part de la voix, modèle par modèle. Voir <see cref="CoutPeriode.Voix"/>.</summary>
        public List<CoutVoix> CoutVoix { get; set; } = [];

        /// <summary>
        /// LES FICHES DE RÉVISION DE LA FAMILLE (lecture du cours, rédaction, quiz) — Camara, le 04/12/2026 : « je veux
        /// voir la dépense au niveau du parent ». Comprise dans <see cref="CoutDollars"/>.
        /// </summary>
        public decimal CoutFichesDollars { get; set; }

        /// <summary>
        /// LES PODCASTS DE LA FAMILLE (texte et voix). La voix n'est rattachée au parent que pour les épisodes produits
        /// depuis le 04/12/2026 (avant, ses appels ne portaient pas le cours). Comprise dans <see cref="CoutDollars"/>.
        /// </summary>
        public decimal CoutPodcastsDollars { get; set; }

        /// <summary>
        /// LE TEMPS RÉELLEMENT PASSÉ EN COURS sur la période affichée, EN
        /// SECONDES (« à la seconde près »). Voulu par Camara le 19/09/2026 : « un parent m'a coûté
        /// 6,69 $ le 17 septembre, mais je ne sais pas les minutes réelles qu'il
        /// a consommées ».
        ///
        /// PAS LA DURÉE CHOISIE EN ENTRANT, ET C'EST TOUT LE POINT : un enfant
        /// peut prendre une séance de quinze minutes, en faire cinq et partir.
        /// C'est recalculé depuis les échanges, avec la même règle que le temps
        /// de cours du tableau de bord : un tour du professeur compte l'écart
        /// avec le message précédent, entre vingt secondes et trois minutes. Une
        /// pause plus longue n'est pas du temps de cours.
        ///
        /// À NE PAS CONFONDRE AVEC <see cref="MinutesConsommees"/>, qui est la
        /// consommation du FORFAIT sur sa période d'abonnement. Les deux ne se
        /// recoupent pas, et c'est voulu : l'un dit ce que le forfait a décompté,
        /// l'autre ce que l'enfant a réellement fait sur les dates regardées.
        /// </summary>
        public int SecondesReellesPeriode { get; set; }

        /// <summary>
        /// LES ÉCHANGES FACTURÉS sur la période affichée : chaque réponse du
        /// professeur est un appel payé, et c'est exactement ce que compte
        /// <see cref="CoutDollars"/> sur la même fenêtre — voulu par Camara le
        /// 19/09/2026. À ne pas confondre avec <see cref="NombreRequetes"/>,
        /// compté depuis l'inscription.
        /// </summary>
        public int ToursPeriode { get; set; }

        /// <summary>
        /// Ce que la famille paie par mois, en centimes.
        ///
        /// SANS LUI, LE COÛT NE VEUT RIEN DIRE. « 22 $ » est un chiffre nu :
        /// c'est excellent en face de 99 €, catastrophique en face de 39,90 €.
        /// La seule question qui compte est le RAPPORT entre les deux, et c'est
        /// lui qui décide de la couleur affichée.
        ///
        /// Un abonnement annuel est ramené au mois : les coûts se lisent par
        /// mois, et comparer un coût mensuel à un prix annuel ferait croire à
        /// une marge douze fois trop belle.
        /// </summary>
        public int? PrixMensuelCentimes { get; set; }
    }

    /// <summary>
    /// Ce que l'ensemble des familles a coûté sur une période.
    ///
    /// LE CHIFFRE QU'ON REGARDE AVANT DE DORMIR. La colonne du tableau dit ce
    /// qu'une famille a coûté depuis son inscription ; celui-ci dit ce que le
    /// produit brûle en ce moment. Les deux sont nécessaires : le premier
    /// juge une formule, le second juge une trésorerie.
    /// </summary>
    public class CoutPeriode
    {
        public DateTime Debut { get; set; }

        public DateTime Fin { get; set; }

        /// <summary>Mesuré, jeton par jeton.</summary>
        public decimal DialogueDollars { get; set; }

        /// <summary>Estimé d'après le nombre de tours de parole.</summary>
        public decimal VoixDollars { get; set; }

        /// <summary>
        /// La voix, modèle par modèle — Camara, le 28/09/2026 : « il faut
        /// préciser OpenAI GPT ou Gemini ; si je bascule de l'un à l'autre, les
        /// prix doivent être différenciés ; si je n'utilise pas l'un, il
        /// n'apparaît pas ». Seuls les modèles qui ont parlé sur la période
        /// y figurent, du plus cher au moins cher.
        /// </summary>
        public List<CoutVoix> Voix { get; set; } = [];

        /// <summary>
        /// Ce que les tâches de fond ont consommé. Mesuré, comme le dialogue.
        ///
        /// Décrire une planche, en cartographier les repères, observer une
        /// séance, transcrire un document : quatre postes qui appellent le
        /// modèle sans appartenir à aucune conversation. Ils dépensaient sans
        /// laisser de trace — une facture qui monte pendant qu'un tableau de
        /// bord reste immobile n'aide personne.
        /// </summary>
        public decimal TachesDeFondDollars { get; set; }

        /// <summary>Le détail par poste, du plus cher au moins cher.</summary>
        public List<PosteCout> Postes { get; set; } = [];

        /// <summary>
        /// LA GÉNÉRATION DES FICHES DE RÉVISION (15/10/2026) — Camara : « il
        /// faudrait une nouvelle ligne génération de fiches ». Une dépense des
        /// familles, pas une tâche de fond : l'enfant l'a demandée. Lecture des
        /// cours et rédaction des fiches, au tarif exact des jetons.
        /// </summary>
        public decimal FichesDollars { get; set; }

        /// <summary>Appels au modèle pour les fiches (lectures + rédactions).</summary>
        public int FichesAppels { get; set; }

        /// <summary>Fiches créées sur la période (celles supprimées depuis ne comptent plus).</summary>
        public int FichesCreees { get; set; }

        /// <summary>Cours envoyés à la lecture sur la période.</summary>
        public int CoursLus { get; set; }

        /// <summary>
        /// LES PODCASTS (15/11/2026) — Camara : « une ligne podcasts avec le montant, même si c'est lié à Gemini ; ça ne
        /// vient pas de la discussion avec les élèves ». Une dépense des familles : le texte (lecture du cours,
        /// rédaction des épisodes) et la voix des épisodes, qui ne sont plus ni dans les frais de fond ni dans la
        /// synthèse vocale des cours.
        /// </summary>
        public decimal PodcastsDollars { get; set; }

        public decimal PodcastsTexteDollars { get; set; }

        public decimal PodcastsVoixDollars { get; set; }

        /// <summary>Appels au modèle pour les podcasts (texte et voix).</summary>
        public int PodcastsAppels { get; set; }

        /// <summary>Épisodes créés sur la période.</summary>
        public int PodcastsEpisodes { get; set; }

        /// <summary>Cours envoyés en podcast sur la période.</summary>
        public int PodcastsCours { get; set; }

        /// <summary>
        /// LES DOCUMENTS ENVOYÉS PAR LES ENFANTS (26/11/2026) — Camara : « dans la partie consommé par les familles,
        /// le prix de quand un enfant upload un document ». La lecture d'une pièce jointe de séance, du cours d'un
        /// contrôle, des documents d'un examen blanc et leur rangement par matière : sortis des frais de fond. Ce que le
        /// professeur en dit ensuite en séance reste dans le dialogue.
        /// </summary>
        public decimal DocumentsDollars { get; set; }

        /// <summary>Appels au modèle pour lire ou ranger ces documents.</summary>
        public int DocumentsAppels { get; set; }

        public decimal TotalDollars { get; set; }

        /// <summary>Tours de parole du professeur sur la période.</summary>
        public int Tours { get; set; }

        /// <summary>
        /// Le temps de cours de la période, en minutes.
        ///
        /// RECALCULÉ, ET PAS RELEVÉ. Le compteur officiel — celui qui décrémente
        /// le forfait — est cumulé par période d'abonnement : il ne se découpe
        /// ni par jour ni par semaine. Pour répondre « combien d'heures cette
        /// semaine », il faut donc refaire le calcul depuis les messages, avec
        /// la règle exacte du décompte : l'écart depuis le tour précédent,
        /// plancher à vingt secondes, et vingt secondes forfaitaires au-delà de
        /// trois minutes de silence.
        ///
        /// IL EST LÉGÈREMENT INFÉRIEUR AU COMPTEUR, d'environ un dixième sur les
        /// données actuelles, et c'est normal : les conversations purgées au
        /// bout d'un an ont emporté leurs messages, pas les minutes déjà
        /// décomptées. Ce chiffre mesure donc le temps de cours ENCORE
        /// TRAÇABLE, ce qui est exactement ce qu'on veut voir par période.
        /// </summary>
        public int MinutesTravaillees { get; set; }
    }

    /// <summary>
    /// Ce qu'a coûté la voix d'UN modèle sur la période : qui (`openai`,
    /// `gemini`), lequel, combien de tours il a dits, combien de dollars.
    /// </summary>
    public class CoutVoix
    {
        public string Fournisseur { get; set; } = string.Empty;

        public string Modele { get; set; } = string.Empty;

        public int Tours { get; set; }

        /// <summary>Le prix appliqué à la minute qui a servi au calcul.</summary>
        public decimal PrixMinute { get; set; }

        public decimal Dollars { get; set; }

        /// <summary>
        /// MESURÉ OU ESTIMÉ — Camara, le 03/10/2026. Depuis cette date, chaque
        /// appel de synthèse est journalisé avec ses jetons (ceux que Gemini
        /// renvoie ; pour OpenAI, déduits des secondes d'audio reçues) : quand
        /// la période en a, `Dollars` est leur somme au tarif de la grille et
        /// `Mesure` est vrai. Avant, et pour les tours sans appel journalisé,
        /// on en reste à l'estimation par tour de parole, et `Mesure` est faux.
        /// </summary>
        public bool Mesure { get; set; }

        /// <summary>Appels de synthèse journalisés sur la période.</summary>
        public int Appels { get; set; }

        public long JetonsEntree { get; set; }

        /// <summary>Les jetons audio — c'est eux qui font le prix.</summary>
        public long JetonsSortie { get; set; }
    }

    /// <summary>
    /// Un poste de dépense de fond : lequel, combien d'appels, combien de
    /// dollars. C'est ce détail qui transforme « ma facture monte » en « la
    /// cartographie des repères tourne en boucle ».
    /// </summary>
    public class PosteCout
    {
        public string Origine { get; set; } = string.Empty;

        public int Appels { get; set; }

        public decimal Dollars { get; set; }
    }

    /// <summary>Ligne du tableau des élèves, et options du filtre.</summary>
    public class EleveAdmin
    {
        public int Id { get; set; }

        public int ParentId { get; set; }

        public string? Prenom { get; set; }

        public string? Nom { get; set; }

        public int Age { get; set; }

        public Sexe Sexe { get; set; }

        /// <summary>L'avatar choisi (code du catalogue du front), null = celui par défaut.</summary>
        public string? Avatar { get; set; }

        public string? NiveauLibelle { get; set; }

        /// <summary>
        /// LA CLASSE ELLE-MÊME, ET PAS SEULEMENT SON LIBELLÉ — Camara, le
        /// 16/09/2026 : « je suis admin, je dois tout contrôler ». L'écran
        /// d'administration ne pouvait ni changer la classe ni toucher aux
        /// spécialités : il ne recevait qu'un libellé, inutilisable dans une
        /// liste déroulante. Le parent, lui, avait tout.
        /// </summary>
        public int NiveauScolaireId { get; set; }

        /// <summary>L'enfant a l'espagnol en LVB — même sens que côté parent.</summary>
        public bool Lv2Espagnol { get; set; }

        /// <summary>Les codes des spécialités de la voie générale, vides ailleurs.</summary>
        public List<string> Specialites { get; set; } = [];

        public int? AcademieId { get; set; }

        public string? AcademieLibelle { get; set; }

        /// <summary>
        /// Le RANG de la classe dans l échelle scolaire, du CP à la terminale.
        ///
        /// Le libellé ne suffit pas à trier : par ordre alphabétique, « 3e »
        /// précède « 6e » qui précède « CM1 » — exactement l envers de la
        /// progression. Ce rang existe déjà en base pour décider des matières
        /// au programme ; il descend maintenant jusqu au tableau, qui n avait
        /// aucun moyen de ranger une colonne « classe » honnêtement.
        /// </summary>
        public int NiveauOrdre { get; set; }

        public string? ParentMail { get; set; }

        public DateTime DateCreation { get; set; }

        public DateTime? DerniereActivite { get; set; }

        public int NombreRequetes { get; set; }
    }

    /// <summary>
    /// La place occupée par la base, et ce qui la fait grossir.
    ///
    /// POURQUOI CET ÉCRAN EXISTE
    /// -------------------------
    /// SQL Server Express plafonne à dix gigaoctets — vérifié en production,
    /// pas supposé. Une base pleine n'accepte plus une seule écriture : ce
    /// n'est pas une lenteur, c'est l'application entière qui s'arrête, sans
    /// prévenir et un dimanche soir aussi bien qu'un mardi.
    ///
    /// Le chiffre ne s'obtenait qu'en ouvrant un client SQL sur la production.
    /// Personne ne fait ça toutes les semaines, et c'est exactement le genre de
    /// mur qu'on ne voit qu'une fois dedans.
    /// </summary>
    public class EtatBase
    {
        /// <summary>
        /// Ce que rend `SERVERPROPERTY('Edition')`.
        ///
        /// AFFICHÉ TEL QUEL, ET NON INTERPRÉTÉ. Le plafond de dix gigaoctets
        /// n'existe que sur Express : le déduire au lieu de le lire ferait
        /// afficher une jauge fausse le jour d'une migration vers Standard.
        /// </summary>
        public string Edition { get; set; } = string.Empty;

        /// <summary>Le fichier de données. C'est LUI que le plafond borne.</summary>
        public int DonneesMo { get; set; }

        /// <summary>
        /// Le journal des transactions.
        ///
        /// COMPTÉ À PART, PARCE QU'IL N'ENTRE PAS DANS LE PLAFOND. Il occupe du
        /// disque, souvent plusieurs fois les données, mais Express ne borne
        /// que le fichier de données. Les additionner ferait paniquer pour
        /// rien — ou rassurer à tort.
        /// </summary>
        public int JournalMo { get; set; }

        /// <summary>Le plafond de l'édition, ou null si elle n'en a pas.</summary>
        public int? PlafondMo { get; set; }

        /// <summary>
        /// Les octets des documents encore consultables.
        ///
        /// LE SEUL POSTE QU'ON PILOTE. Le reste — messages, fiches, rapports —
        /// croît avec l'usage et ne se règle pas. Celui-ci vaut « dépôts par
        /// jour × jours de rétention », et la rétention est une valeur de
        /// configuration. C'est donc ce chiffre-là qu'on regarde quand la base
        /// grossit, avant de toucher à quoi que ce soit d'autre.
        /// </summary>
        public int DocumentsMo { get; set; }

        /// <summary>Combien de documents portent encore leurs octets.</summary>
        public int DocumentsNombre { get; set; }
    }

    /// <summary>
    /// Une ligne du pot d'heures supplémentaires : achat payé, ou ajustement
    /// de l'exploitant.
    ///
    /// POURQUOI CET HISTORIQUE EXISTE. Le motif d'un ajustement était
    /// enregistré sans être lisible nulle part : il aurait fallu une requête
    /// SQL pour le retrouver, c'est-à-dire jamais. Un motif qu'on ne peut pas
    /// relire ne justifie rien le jour où un parent conteste.
    /// </summary>
    public class LigneHeures
    {
        public DateTime Date { get; set; }

        /// <summary>Négatif pour un retrait.</summary>
        public int Minutes { get; set; }

        /// <summary>Zéro pour un ajustement manuel : rien n'a été encaissé.</summary>
        public int PrixCentimes { get; set; }

        /// <summary>Renseigné sur les ajustements, nul sur les achats.</summary>
        public string? Motif { get; set; }

        /// <summary>Le paiement Stripe, pour retrouver la transaction. Nul si offert.</summary>
        public string? StripePaiementId { get; set; }

        /// <summary>Datée quand les heures ont été reprises après remboursement.</summary>
        public DateTime? DateRemboursement { get; set; }

        /// <summary>
        /// La période sur laquelle ces heures étaient utilisables.
        ///
        /// Affichée parce qu'une recharge NE SE REPORTE PAS : une ligne d'un
        /// mois passé n'explique pas le pot d'aujourd'hui, et sans cette date
        /// on chercherait longtemps pourquoi les comptes ne tombent pas juste.
        /// </summary>
        public DateTime PeriodeDebut { get; set; }
    }
}

namespace SchoolWebApp.Domain.Models
{
    /// <summary>
    /// L'ÉTAT D'UN COMPTE PARENT — voulu par Camara le 16/10/2026, pour la
    /// colonne « État » et le filtre de l'administration. Du plus grave au
    /// plus ordinaire, c'est aussi l'ordre de priorité :
    ///
    /// - banni : son adresse est bannie ;
    /// - suspendu : un prélèvement refusé et rien de réglé depuis deux
    ///   semaines (les relances de Stripe sont finies), ou Stripe a clos
    ///   l'abonnement sur l'impayé — jusqu'à ce que la facture soit réglée ;
    /// - refuse (« Paiement refusé ») : un prélèvement n'est pas passé, les
    ///   relances de Stripe sont en cours ;
    /// - essai (« En essai ») : l'essai gratuit est en cours — Camara : « je
    ///   saurai les parents qui sont actuellement en essai » ;
    /// - actif : tout est en ordre (formule payée, compte exempté). L'heure
    ///   qui sépare une échéance Stripe de son prélèvement compte comme
    ///   active ; au-delà d'un jour sans paiement confirmé (webhook perdu),
    ///   les séances sont suspendues et le compte se lit « paiement refusé » ;
    /// - inactif : aucun abonnement, résilié, essai terminé, ou en pause.
    ///
    /// Les séances, elles, suivent `AbonnementRepository.VerifierAsync` :
    /// dès le refus, elles sont suspendues (option A) — l'état ne fait que
    /// nommer la situation pour l'administration.
    /// </summary>
    public static class EtatsCompte
    {
        public const string Actif = "actif";
        public const string Inactif = "inactif";
        public const string PaiementRefuse = "refuse";
        public const string EnEssai = "essai";
        public const string Suspendu = "suspendu";
        public const string Banni = "banni";

        /// <summary>
        /// ABONNEMENT OFFERT PAR L'ADMINISTRATION — Camara, le 06/12/2026 : « pour les comptes offerts, je veux le statut
        /// Offert ». Un compte qui serait « actif » mais dont l'abonnement en cours a été offert.
        /// </summary>
        public const string Offert = "offert";

        /// <summary>Au-delà, un paiement refusé devient un compte suspendu.</summary>
        public static readonly TimeSpan DelaiAvantSuspension = TimeSpan.FromDays(14);

        /// <summary>L'état, d'après l'abonnement le plus récent (null : aucun).</summary>
        public static string Calculer(
            bool banni, string? statut, DateTime? impayeDepuis, DateTime periodeFin,
            DateTime? dateFin, DateTime? resiliationDemandeeLe, bool parStripe, bool essai, DateTime maintenant)
        {
            if (banni) return Banni;
            if (statut is null) return Inactif;

            if (impayeDepuis is DateTime depuis)
            {
                return statut == "Resilie" || maintenant - depuis >= DelaiAvantSuspension
                    ? Suspendu
                    : PaiementRefuse;
            }

            if (statut != "Actif") return Inactif;                         // résilié, en pause
            if (dateFin is DateTime fin && fin <= maintenant) return Inactif; // essai terminé
            if (resiliationDemandeeLe is not null && periodeFin <= maintenant) return Inactif;
            if (essai) return EnEssai;
            if (parStripe && periodeFin.AddDays(1) <= maintenant) return PaiementRefuse;

            return Actif;
        }
    }
}

namespace SchoolWebApp.Domain.Models
{
    /// <summary>
    /// UN MOUVEMENT D'ABONNEMENT, AVEC SON PARENT — Camara, le 12/11/2026 : sous le graphique « Entrées et sorties » de
    /// la fréquentation, la liste des parents qui ont pris un abonnement, demandé une résiliation, ou dont la résiliation
    /// a pris effet. Mêmes règles que les barres du graphique (<see cref="PointAbonnements"/>) : la liste et les chiffres
    /// se recoupent toujours.
    /// </summary>
    public class MouvementAbonnement
    {
        /// <summary>« abonnement », « demande » ou « resiliation ».</summary>
        public string Type { get; set; } = string.Empty;

        /// <summary>L'instant du mouvement, en UTC.</summary>
        public DateTime Date { get; set; }

        public int ParentId { get; set; }

        public string? Prenom { get; set; }

        public string? Nom { get; set; }

        public string? Mail { get; set; }

        public string? Offre { get; set; }
    }
}
