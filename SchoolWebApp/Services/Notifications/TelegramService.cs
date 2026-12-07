using System.Text;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Api.Services.Notifications
{
    /// <summary>Ce que l'alerte Telegram d'un prélèvement refusé dit du client (04/12/2026).</summary>
    public record PaiementRefuseTelegram(
        Parent? Parent,
        string? Formule,
        string Montant,
        long? Tentative,
        DateTime? ProchaineTentative,
        bool PremierRefus,
        bool CourrielEnvoye,
        string? ClientStripe,
        string? Motif);

    /// <summary>
    /// Les alertes Telegram de l'exploitant.
    ///
    /// POURQUOI CES ÉVÉNEMENTS-LÀ ET PAS D'AUTRES
    /// ------------------------------------------
    /// Quatre moments où quelque chose bouge : quelqu'un arrive, quelqu'un
    /// paie, quelqu'un s'en va, quelqu'un écrit. Ce sont les seuls qu'on veut
    /// savoir dans la minute, sans ouvrir un tableau de bord.
    ///
    /// QUATRE BOTS, QUATRE SALONS, ET C'EST VOULU. Un salon unique mélangerait
    /// une inscription anodine et une résiliation ; la seconde se noierait dans
    /// les premières, or c'est celle à laquelle on veut réagir vite.
    ///
    /// UNE ALERTE NE DOIT JAMAIS CASSER CE QU'ELLE OBSERVE. Toutes les erreurs
    /// sont avalées et journalisées : Telegram indisponible, jeton révoqué,
    /// réseau coupé — rien de tout cela ne doit empêcher un parent de
    /// s'abonner ou de résilier. Le message est perdu, l'opération réussit.
    /// </summary>
    public interface ITelegramService
    {
        /// <summary>Un parent vient de créer son compte.</summary>
        Task NotifierNouveauParentAsync(string? prenom, string? nom, string? mail);

        /// <summary>Un parent vient de souscrire, ou de changer de formule.</summary>
        /// <param name="changement">
        /// Vrai pour un changement de formule. Le titre du message en dépend :
        /// une souscription et un changement se lisent très différemment quand
        /// on compte ses abonnés.
        /// </param>
        Task NotifierAbonnementAsync(
            Parent? parent, string formule, string? periodicite, bool changement);

        /// <summary>
        /// Une famille vient de déposer un avis.
        ///
        /// ENVOYÉ AVANT PUBLICATION, et c'est tout l'intérêt : l'avis n'est
        /// visible de personne tant qu'il n'a pas été relu. Sans cette
        /// alerte, il faudrait ouvrir le tableau de bord au hasard pour
        /// découvrir qu'une famille attend depuis trois jours.
        /// </summary>
        Task NotifierAvisAsync(
            string? mail, int note, string? titre, string? commentaire, DateTime quand);

        /// <summary>Un parent a demandé la résiliation de son abonnement.</summary>
        Task NotifierResiliationAsync(Parent? parent, string? formule, DateTime? finPeriode);

        /// <summary>
        /// Quelqu'un a écrit par le formulaire de contact.
        /// </summary>
        /// <param name="connecte">
        /// Vrai si l'adresse vient du jeton et non du formulaire. La nuance
        /// compte pour répondre : l'adresse d'un membre connecté est certifiée,
        /// celle d'un visiteur est déclarative et peut être fautive.
        /// </param>
        /// <summary>
        /// Prévient que la série des bilans dépasse le nombre de jours
        /// d'étalement qu'on s'est fixé.
        ///
        /// C'EST UNE ALERTE DE CROISSANCE, PAS UNE PANNE. Rien n'est cassé :
        /// l'étalement absorbe la charge tout seul. Mais chaque jour ajouté
        /// éloigne le dernier groupe de parents de son lundi, et au-delà d'un
        /// certain point la bonne réponse n'est plus technique — c'est de payer
        /// une offre supérieure. Ce message est là pour que la décision se
        /// prenne À TEMPS, et non le jour où un parent écrit qu'il n'a rien
        /// reçu.
        /// </summary>
        Task NotifierEtalementBilansAsync(int total, int groupes, int budget, int seuil);

        Task NotifierContactAsync(
            string? nom, string? mail, string? sujet, string? message, bool connecte);

        /// <summary>
        /// Un signalement vient d'être déposé depuis le bouton « Signaler ».
        ///
        /// PARTAGE LE SALON DU CONTACT, à dessein : les deux sont le même
        /// genre d'événement — quelqu'un signale quelque chose — et n'ont pas
        /// besoin d'un salon à part.
        /// </summary>
        /// <param name="eleve">
        /// Prénom de l'enfant si c'est lui qui a signalé, null si c'est le
        /// parent — la nuance compte pour savoir à qui s'adresser en le lisant.
        /// </param>
        Task NotifierSignalementAsync(
            string categorie, string? mail, string? description, string? eleve);

        /// <summary>
        /// Une idée d'évolution vient d'être notée — voulu par Camara le
        /// 17/09/2026.
        ///
        /// DANS LE SALON DES SIGNALEMENTS, comme les pannes de fournisseur :
        /// c'est celui qu'on regarde pour savoir ce qui bouge sur le produit, et
        /// une idée notée entre deux séances n'a pas de meilleur endroit où
        /// atterrir. Ouvrir un salon de plus reviendrait à en avoir un que
        /// personne ne lit.
        /// </summary>
        /// <param name="auteur">Prénom et nom de qui l'a notée, ou null.</param>
        Task NotifierIdeeAsync(
            string titre, string urgence, string? description, string? auteur);

        /// <summary>
        /// Anthropic, OpenAI ou Google Gemini vient de passer au rouge ou à l'orange — ou
        /// fonctionne de nouveau.
        ///
        /// DANS LE SALON DES SIGNALEMENTS, voulu par Camara le 15/09/2026 :
        /// c'est celui qu'on regarde quand quelque chose ne va pas, et un
        /// professeur muet est d'abord un problème technique que les familles
        /// signaleront par le même bouton.
        /// </summary>
        /// <param name="libelleStatut">L'état en toutes lettres (« Crédit épuisé »).</param>
        /// <param name="retabli">Vrai pour annoncer le retour à la normale.</param>
        /// <summary>
        /// UN COURRIEL ARRIVÉ dans une boîte surveillée (19/10/2026), vers le
        /// groupe Telegram des emails (`TelegramEmails`).
        /// </summary>
        Task NotifierMailRecuAsync(string boite, string? deNom, string? deAdresse, string? sujet, string? extrait);

        /// <summary>
        /// UN PRÉLÈVEMENT REFUSÉ — Camara, le 04/12/2026 : « que ça envoie un message dans le canal Telegram des mails
        /// pour me dire que tel client a eu un paiement refusé, avec les informations du client ». À CHAQUE tentative
        /// refusée (le parent, lui, n'est prévenu qu'à la première) : on suit ainsi les nouvelles tentatives de Stripe.
        /// </summary>
        Task NotifierPaiementRefuseAsync(PaiementRefuseTelegram refus);

        /// <summary>
        /// LE PAIEMENT QUI REPREND — Camara, le 06/12/2026 : « pour les familles dont le paiement a été refusé et qui a
        /// repris, un message pour me dire que le paiement est passé et que l'abonnement de telle famille a repris ».
        /// Une facture payée qui solde un impayé ouvert ; dans le même canal que les refus.
        /// </summary>
        Task NotifierPaiementReprisAsync(
            Parent? parent, string? formule, string montant, DateTime impayeDepuis, DateTime finPeriode, string? clientStripe);

        /// <summary>
        /// UN PARRAINAGE RÉCOMPENSÉ — Camara, le 05/12/2026 : le filleul a payé son premier mois, le parrain gagne sa
        /// réduction. Dans le canal des abonnements.
        /// </summary>
        Task NotifierParrainageAsync(
            Parent? parrain, Parent? filleul, int reductionParrain, int reductionFilleul, int reductionTotale,
            bool posee, bool courrielEnvoye);

        /// <summary>
        /// UN SIGNALEMENT ADMIN vient d'être créé (bouton à côté du bouclier) — Camara, le 06/11/2026 : « quand il y a
        /// un nouveau signalement admin, envoie un message dans le groupe Telegram des mails ».
        /// </summary>
        /// <param name="jeu">« Tests CP › Test CP », ou null s'il n'est relié à aucun jeu de test.</param>
        Task NotifierSignalementAdminAsync(
            string categorie, string? auteur, string? description, string? competence, string? jeu);

        Task NotifierFournisseurAsync(
            SchoolWebApp.Api.Services.Fournisseurs.EtatFournisseur etat, string libelleStatut, bool retabli);

        /// <summary>
        /// Un fournisseur d'IA a changé un prix, et la veille l'a appliqué à nos
        /// calculs — voulu par Camara le 19/09/2026. Dans le salon des messages
        /// de contact, avec les autres alertes des fournisseurs.
        /// </summary>
        /// <param name="lignes">Une ligne par prix changé : « Entrée : 2 $ → 2,50 $ ».</param>
        Task NotifierTarifAsync(string fournisseur, string modele, IReadOnlyList<string> lignes);

        /// <summary>
        /// La veille des tarifs n'arrive plus à lire la page d'un fournisseur,
        /// ou y lit un prix douteux qu'elle refuse d'appliquer.
        /// </summary>
        Task NotifierVeilleTarifsAsync(string fournisseur, string probleme);

        /// <summary>
        /// LES ANNALES, UNE FOIS PAR AN (29/11/2026) — Camara : « l'alerte Telegram est très importante ». Les sujets
        /// de l'année sont trouvés (fiches à valider), ou la page reste introuvable (lien à coller dans l'admin).
        /// </summary>
        Task NotifierAnnalesAsync(string titre, IReadOnlyList<string> lignes);
    }

    public class TelegramService : ITelegramService
    {
        /// <summary>Le client HTTP nommé des alertes (voir <see cref="AjouterClientHttp"/>).</summary>
        public const string NomClientHttp = "Telegram";

        /// <summary>
        /// LE JETON DU BOT NE DOIT JAMAIS ARRIVER DANS LES JOURNAUX (24/11/2026).
        ///
        /// Telegram met le jeton DANS L'ADRESSE (…/bot&lt;jeton&gt;/sendMessage), et
        /// la fabrique HTTP de .NET journalise l'adresse de chaque requête au
        /// niveau Information (« Start processing HTTP request POST … »), deux
        /// lignes par envoi : avec le client par défaut, chaque alerte écrivait
        /// le jeton en clair dans les journaux de l'API. Ce client nommé n'a
        /// aucun de ces journaux ; nos propres messages (refus, repli, panne)
        /// ne citent que la réponse de Telegram et le salon, jamais le jeton.
        /// </summary>
        public static IHttpClientBuilder AjouterClientHttp(IServiceCollection services) =>
            services.AddHttpClient(NomClientHttp).RemoveAllLoggers();

        private readonly IHttpClientFactory _fabrique;
        private readonly ILogger<TelegramService> _logger;

        private readonly string? _parentToken;
        private readonly string? _parentChatId;
        private readonly string? _abonnementToken;
        private readonly string? _abonnementChatId;
        private readonly string? _resiliationToken;
        private readonly string? _resiliationChatId;
        private readonly string? _avisToken;
        private readonly string? _avisChatId;
        private readonly string? _contactToken;
        private readonly string? _contactChatId;
        private readonly string? _exploitationToken;
        private readonly string? _exploitationChatId;
        private readonly string? _emailsToken;
        private readonly string? _emailsChatId;

        public TelegramService(
            IHttpClientFactory fabrique, IConfiguration config, ILogger<TelegramService> logger)
        {
            _fabrique = fabrique ?? throw new ArgumentNullException(nameof(fabrique));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));

            _parentToken = config["TelegramNouveauParent:BotToken"];
            _parentChatId = config["TelegramNouveauParent:ChatId"];
            _abonnementToken = config["TelegramAbonnement:BotToken"];
            _abonnementChatId = config["TelegramAbonnement:ChatId"];
            _resiliationToken = config["TelegramResiliation:BotToken"];
            _resiliationChatId = config["TelegramResiliation:ChatId"];
            _avisToken = config["TelegramAvis:BotToken"];
            _avisChatId = config["TelegramAvis:ChatId"];
            _contactToken = config["TelegramContact:BotToken"];
            _contactChatId = config["TelegramContact:ChatId"];

            // LES ALERTES D'EXPLOITATION, AVEC REPLI SUR LE SALON DES
            // ABONNEMENTS.
            //
            // Ce sont des messages rares et techniques : croissance qui dépasse
            // le quota d'envoi, et ce qui viendra s'y ajouter. Ils méritent leur
            // propre salon, mais en créer un est une démarche manuelle chez
            // BotFather — et tant qu'elle n'est pas faite, une alerte qui ne
            // part nulle part ne vaut rien. Le salon des abonnements est le
            // moins mauvais repli : il parle déjà d'argent, et l'action
            // attendue ici est justement de payer une offre supérieure.
            _exploitationToken = config["TelegramExploitation:BotToken"];
            _exploitationChatId = config["TelegramExploitation:ChatId"];

            if (string.IsNullOrWhiteSpace(_exploitationToken))
            {
                _exploitationToken = _abonnementToken;
                _exploitationChatId = _abonnementChatId;
            }

            // LE GROUPE DES EMAILS (19/10/2026) : C'EST CELUI DU SALON CONTACT —
            // Camara : « c'est le même groupe » que les demandes de contact et
            // les alertes des fournisseurs. Vide, `TelegramEmails` reprend donc
            // le bot et le salon de `TelegramContact` ; renseigné, il les remplace.
            _emailsToken = config["TelegramEmails:BotToken"];
            _emailsChatId = config["TelegramEmails:ChatId"];
            if (string.IsNullOrWhiteSpace(_emailsToken)) _emailsToken = _contactToken;
            if (string.IsNullOrWhiteSpace(_emailsChatId)) _emailsChatId = _contactChatId;
        }

        public Task NotifierMailRecuAsync(string boite, string? deNom, string? deAdresse, string? sujet, string? extrait)
        {
            var de = string.IsNullOrWhiteSpace(deNom) ? deAdresse : $"{deNom} <{deAdresse}>";

            var sb = new StringBuilder();
            sb.AppendLine("📬 *Nouveau mail*");
            sb.AppendLine($"— Boîte : {Echapper(boite)}");
            sb.AppendLine($"— De : {Echapper(de ?? "inconnu")}");
            sb.AppendLine($"— Objet : {Echapper(string.IsNullOrWhiteSpace(sujet) ? "(sans objet)" : sujet)}");
            if (!string.IsNullOrWhiteSpace(extrait)) sb.AppendLine($"— Début : {Echapper(extrait)}");
            sb.AppendLine($"— Le : {Horodatage()}");

            return EnvoyerAsync(_emailsToken, _emailsChatId, sb.ToString());
        }

        public Task NotifierPaiementRefuseAsync(PaiementRefuseTelegram refus)
        {
            var sb = new StringBuilder();
            sb.AppendLine(refus.PremierRefus ? "🚫 *Paiement refusé*" : "🚫 *Paiement encore refusé*");

            AjouterParent(sb, refus.Parent);
            if (refus.Parent is not null) sb.AppendLine($"— N° parent : {Echapper(refus.Parent.Id.ToString())}");
            if (!string.IsNullOrWhiteSpace(refus.Formule)) sb.AppendLine($"— Formule : {Echapper(refus.Formule)}");
            sb.AppendLine($"— Montant : {Echapper(refus.Montant)}");
            if (refus.Tentative is > 0) sb.AppendLine($"— Tentative n° {Echapper(refus.Tentative.Value.ToString())}");
            if (!string.IsNullOrWhiteSpace(refus.Motif)) sb.AppendLine($"— Motif : {Echapper(refus.Motif)}");
            sb.AppendLine(refus.ProchaineTentative is DateTime suivante
                ? $"— Prochaine tentative : {Echapper(HeureFrance.Locale(suivante).ToString("dd/MM/yyyy 'à' HH:mm"))}"
                : "— Plus de tentative automatique prévue");
            sb.AppendLine(refus.PremierRefus
                ? "— Courriel « Paiement refusé » : " + (refus.CourrielEnvoye ? "envoyé au parent" : "NON envoyé")
                : "— Pas de nouveau courriel au parent \\(déjà prévenu\\)");
            if (!string.IsNullOrWhiteSpace(refus.ClientStripe))
            {
                sb.AppendLine($"— Stripe : {Echapper($"https://dashboard.stripe.com/customers/{refus.ClientStripe}")}");
            }
            sb.AppendLine($"— Le : {Horodatage()}");

            return EnvoyerAsync(_emailsToken, _emailsChatId, sb.ToString());
        }

        public Task NotifierPaiementReprisAsync(
            Parent? parent, string? formule, string montant, DateTime impayeDepuis, DateTime finPeriode, string? clientStripe)
        {
            var sb = new StringBuilder();
            sb.AppendLine("✅ *Paiement passé : l’abonnement a repris*");

            AjouterParent(sb, parent);
            if (parent is not null) sb.AppendLine($"— N° parent : {Echapper(parent.Id.ToString())}");
            if (!string.IsNullOrWhiteSpace(formule)) sb.AppendLine($"— Formule : {Echapper(formule)}");
            sb.AppendLine($"— Montant réglé : {Echapper(montant)}");
            sb.AppendLine($"— Refusé depuis le : {Echapper(HeureFrance.Locale(impayeDepuis).ToString("dd/MM/yyyy 'à' HH:mm"))}");
            sb.AppendLine($"— Abonnement payé jusqu’au : {Echapper(HeureFrance.Locale(finPeriode).ToString("dd/MM/yyyy"))}");
            if (!string.IsNullOrWhiteSpace(clientStripe))
            {
                sb.AppendLine($"— Stripe : {Echapper($"https://dashboard.stripe.com/customers/{clientStripe}")}");
            }
            sb.AppendLine($"— Le : {Horodatage()}");

            return EnvoyerAsync(_emailsToken, _emailsChatId, sb.ToString());
        }

        public Task NotifierParrainageAsync(
            Parent? parrain, Parent? filleul, int reductionParrain, int reductionFilleul, int reductionTotale,
            bool posee, bool courrielEnvoye)
        {
            var sb = new StringBuilder();
            sb.AppendLine("🤝 *Parrainage récompensé*");
            sb.AppendLine("*Parrain*");
            AjouterParent(sb, parrain);
            sb.AppendLine("*Filleul*");
            AjouterParent(sb, filleul);
            sb.AppendLine($"— Réduction du filleul : {Echapper($"{reductionFilleul} %")}");
            sb.AppendLine($"— Réduction du parrain : {Echapper($"{reductionParrain} %")} \\(total en attente : {Echapper($"{reductionTotale} %")}\\)");
            sb.AppendLine(posee
                ? "— Posée sur la prochaine facture du parrain"
                : "— Gardée : le parrain n’a pas d’abonnement en cours");
            sb.AppendLine("— Courriel au parrain : " + (courrielEnvoye ? "envoyé" : "NON envoyé"));
            sb.AppendLine($"— Le : {Horodatage()}");

            return EnvoyerAsync(_abonnementToken, _abonnementChatId, sb.ToString());
        }

        public Task NotifierNouveauParentAsync(string? prenom, string? nom, string? mail)
        {
            var sb = new StringBuilder();
            sb.AppendLine("👋 *Nouveau parent inscrit*");
            sb.AppendLine($"— Prénom : {Echapper(prenom)}");
            sb.AppendLine($"— Nom : {Echapper(nom)}");
            sb.AppendLine($"— Email : {Echapper(mail)}");
            sb.AppendLine($"— Le : {Horodatage()}");

            return EnvoyerAsync(_parentToken, _parentChatId, sb.ToString());
        }

        public Task NotifierAbonnementAsync(
            Parent? parent, string formule, string? periodicite, bool changement)
        {
            var sb = new StringBuilder();

            // Le titre porte la distinction : c'est la première ligne qu'on lit
            // sur un téléphone, souvent la seule.
            sb.AppendLine(changement
                ? "🔄 *Changement de formule*"
                : "💳 *Nouvel abonnement*");

            AjouterParent(sb, parent);
            sb.AppendLine($"— Formule : {Echapper(formule)}");

            if (!string.IsNullOrWhiteSpace(periodicite))
            {
                sb.AppendLine($"— Rythme : {Echapper(periodicite)}");
            }

            sb.AppendLine($"— Le : {Horodatage()}");

            return EnvoyerAsync(_abonnementToken, _abonnementChatId, sb.ToString());
        }

        public Task NotifierResiliationAsync(Parent? parent, string? formule, DateTime? finPeriode)
        {
            var sb = new StringBuilder();
            sb.AppendLine("⚠️ *Demande de résiliation*");

            AjouterParent(sb, parent);

            if (!string.IsNullOrWhiteSpace(formule))
            {
                sb.AppendLine($"— Formule : {Echapper(formule)}");
            }

            // LA DATE DE FIN EST LE SEUL CHIFFRE ACTIONNABLE DU MESSAGE.
            //
            // Une résiliation ne coupe rien tout de suite : l'accès court
            // jusqu'au bout de la période payée, et la décision s'annule
            // jusque-là. C'est la fenêtre pendant laquelle on peut encore
            // écrire au parent.
            if (finPeriode is not null)
            {
                sb.AppendLine($"— Accès jusqu'au : {Echapper(finPeriode.Value.ToString("dd/MM/yyyy"))}");
            }

            sb.AppendLine($"— Le : {Horodatage()}");

            return EnvoyerAsync(_resiliationToken, _resiliationChatId, sb.ToString());
        }

        /// <summary>
        /// Un avis vient d'être déposé, et il attend une relecture.
        ///
        /// LA NOTE EN ÉTOILES PLEINES ET VIDES, pas en chiffres. « 2/5 » se
        /// lit, « ★★☆☆☆ » se voit — et sur un téléphone, en diagonale, entre
        /// deux notifications, c'est la différence entre repérer un mécontent
        /// tout de suite et le découvrir la semaine suivante.
        ///
        /// LE COMMENTAIRE EST TRONQUÉ À 400 CARACTÈRES. Telegram refuse
        /// au-delà de 4096, et un avis peut en faire 2000 : le message
        /// partirait en erreur, donc pas du tout. On en envoie de quoi
        /// décider, le reste se lit dans le tableau de bord.
        /// </summary>
        public Task NotifierAvisAsync(
            string? mail, int note, string? titre, string? commentaire, DateTime quand)
        {
            var sb = new StringBuilder();

            var etoiles = new string('★', Math.Clamp(note, 0, 5))
                          + new string('☆', 5 - Math.Clamp(note, 0, 5));

            sb.AppendLine($"⭐ *Nouvel avis* — {Echapper(etoiles)}");
            sb.AppendLine($"— De : {Echapper(mail)}");
            sb.AppendLine($"— Note : {note}/5");

            if (!string.IsNullOrWhiteSpace(titre))
            {
                sb.AppendLine($"— Titre : {Echapper(titre)}");
            }

            if (!string.IsNullOrWhiteSpace(commentaire))
            {
                var texte = commentaire.Length > 400
                    ? commentaire[..400] + "…"
                    : commentaire;

                sb.AppendLine($"— Avis : {Echapper(texte)}");
            }

            sb.AppendLine($"— Écrit le : {Echapper(ALHeureDeParis(quand))}");
            // LE POINT EST ÉCHAPPÉ À LA MAIN, comme à la ligne de l’étalement
            // plus bas. En MarkdownV2 il est réservé : sans la barre oblique,
            // Telegram rejette le message ENTIER en 400 — et le rejet est muet,
            // puisque personne ne surveille l’absence d’une alerte. Ce point-là
            // a coûté une alerte qui n’est jamais partie.
            sb.AppendLine("— En attente de relecture\\.");

            return EnvoyerAsync(_avisToken, _avisChatId, sb.ToString());
        }

        public Task NotifierEtalementBilansAsync(int total, int groupes, int budget, int seuil)
        {
            var sb = new StringBuilder();
            sb.AppendLine("📈 *Bilans : l'étalement dépasse le seuil*");
            sb.AppendLine($"— Bilans à envoyer : {Echapper(total.ToString())}");
            sb.AppendLine($"— Étalés sur : {Echapper(groupes.ToString())} jours");
            sb.AppendLine($"— Seuil fixé : {Echapper(seuil.ToString())} jours");
            sb.AppendLine($"— Budget actuel : {Echapper(budget.ToString())} courriels/jour");
            sb.AppendLine();
            sb.AppendLine("Rien n'est cassé : la série s'étale toute seule\\.");
            sb.AppendLine(
                "Mais le dernier groupe de parents reçoit son bilan "
                + $"{Echapper((groupes - 1).ToString())} jours après lundi\\.");
            sb.AppendLine();
            sb.AppendLine(
                "*Pour revenir à moins de jours* : passer à une offre supérieure "
                + "chez le service d'envoi, puis remonter `Bilans:BilansParJour` "
                + "dans la configuration\\.");
            sb.AppendLine($"— Le : {Horodatage()}");

            return EnvoyerAsync(_exploitationToken, _exploitationChatId, sb.ToString());
        }

        public Task NotifierContactAsync(
            string? nom, string? mail, string? sujet, string? message, bool connecte)
        {
            var sb = new StringBuilder();
            sb.AppendLine("✉️ *Nouveau message de contact*");
            sb.AppendLine($"— Nom : {Echapper(nom)}");
            sb.AppendLine($"— Email : {Echapper(mail)}");

            // Dit d'où vient l'adresse. Celle d'un membre connecté est tirée du
            // jeton, donc certifiée ; celle d'un visiteur est déclarative, et
            // une faute de frappe y envoie la réponse dans le vide.
            sb.AppendLine($"— Compte : {(connecte ? "membre connecté" : "visiteur non connecté")}");

            sb.AppendLine($"— Sujet : {Echapper(sujet)}");
            sb.AppendLine($"— Le : {Horodatage()}");
            sb.AppendLine("———————————————");
            sb.AppendLine(Echapper(Borner(message)));

            return EnvoyerAsync(_contactToken, _contactChatId, sb.ToString());
        }

        private static readonly IReadOnlyDictionary<string, string> LibellesCategorie =
            new Dictionary<string, string>
            {
                ["PROFESSEUR"] = "Problème avec un professeur",
                ["TECHNIQUE"] = "Problème technique",
                ["SUGGESTION"] = "Suggestion",
                ["AUTRE"] = "Autre",
            };

        public Task NotifierSignalementAsync(
            string categorie, string? mail, string? description, string? eleve)
        {
            var sb = new StringBuilder();
            sb.AppendLine("🚩 *Nouveau signalement*");
            sb.AppendLine($"— Thème : {Echapper(LibellesCategorie.GetValueOrDefault(categorie, categorie))}");
            sb.AppendLine($"— Parent : {Echapper(mail)}");

            if (!string.IsNullOrWhiteSpace(eleve))
            {
                sb.AppendLine($"— Signalé par l'enfant : {Echapper(eleve)}");
            }

            sb.AppendLine($"— Le : {Horodatage()}");
            sb.AppendLine("———————————————");
            sb.AppendLine(Echapper(Borner(description)));

            return EnvoyerAsync(_contactToken, _contactChatId, sb.ToString());
        }

        public async Task NotifierSignalementAdminAsync(
            string categorie, string? auteur, string? description, string? competence, string? jeu)
        {
            // TRACÉ, À LA DIFFÉRENCE DES AUTRES ALERTES (06/11/2026) : le premier essai de Camara n'a rien donné, et
            // l'envoi se tait quand le groupe n'est pas configuré. La console dit désormais ce qui s'est passé.
            if (string.IsNullOrWhiteSpace(_emailsToken) || string.IsNullOrWhiteSpace(_emailsChatId))
            {
                _logger.LogWarning("Telegram signalement admin : AUCUN groupe configure (TelegramEmails / TelegramContact vides), rien n'est envoye.");
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("🛠️ *Nouveau signalement admin*");
            sb.AppendLine($"— Thème : {Echapper(LibellesCategorie.GetValueOrDefault(categorie, categorie))}");
            sb.AppendLine($"— Par : {Echapper(auteur)}");

            if (!string.IsNullOrWhiteSpace(jeu))
            {
                sb.AppendLine($"— Jeu de test : {Echapper(jeu)}");
                sb.AppendLine($"— Compétence : {Echapper(competence)}");
                sb.AppendLine("— Ligne posée en KO");
            }
            else
            {
                sb.AppendLine("— Non relié à un jeu de test");
            }

            sb.AppendLine($"— Le : {Echapper(ALHeureDeParis(DateTime.UtcNow))} \\(Paris\\)");
            sb.AppendLine("———————————————");
            sb.AppendLine(Echapper(Borner(description)));

            var envoye = await EnvoyerAsync(_emailsToken, _emailsChatId, sb.ToString());
            if (envoye) _logger.LogInformation("Telegram signalement admin : envoye au groupe des mails.");
            else _logger.LogWarning("Telegram signalement admin : NON envoye (voir la ligne « Telegram : » juste au-dessus).");
        }

        public Task NotifierIdeeAsync(
            string titre, string urgence, string? description, string? auteur)
        {
            var sb = new StringBuilder();
            sb.AppendLine("💡 *Nouvelle idée*");
            sb.AppendLine($"— {Echapper(titre)}");
            sb.AppendLine($"— Urgence : {Echapper(urgence)}");

            if (!string.IsNullOrWhiteSpace(auteur))
            {
                sb.AppendLine($"— Par : {Echapper(auteur)}");
            }

            sb.AppendLine($"— Le : {Horodatage()}");

            // LA DESCRIPTION EST FACULTATIVE : un titre suffit à noter une idée.
            // Sans ce test, le message se terminait par une ligne de tirets et un
            // blanc, ce qui se lit comme un envoi tronqué.
            if (!string.IsNullOrWhiteSpace(description))
            {
                sb.AppendLine("———————————————");
                sb.AppendLine(Echapper(Borner(description)));
            }

            return EnvoyerAsync(_contactToken, _contactChatId, sb.ToString());
        }

        public Task NotifierFournisseurAsync(
            SchoolWebApp.Api.Services.Fournisseurs.EtatFournisseur etat, string libelleStatut, bool retabli)
        {
            var sb = new StringBuilder();

            // [PROD] OU [DEV] EN TÊTE (25/11/2026) : l'API locale de Camara écrit sur le même salon que la prod, et
            // une alerte de son PC a été prise pour une panne de mimia.fr. L'aperçu de la notification le dit déjà.
            var etiquette = string.IsNullOrWhiteSpace(etat.Environnement) ? string.Empty : $"\\[{Echapper(etat.Environnement)}\\] ";

            // La pastille en tête : c'est tout ce qu'on voit dans l'aperçu
            // d'une notification, et elle dit déjà s'il faut agir.
            if (retabli)
            {
                sb.AppendLine($"🟢 {etiquette}*{Echapper(etat.Nom)} fonctionne de nouveau*");
                sb.AppendLine($"— Rétabli : {Echapper(etat.Usage)}");
            }
            else
            {
                var pastille = SchoolWebApp.Api.Services.Fournisseurs.StatutFournisseur.Bloquant(etat.Statut)
                    ? "🔴"
                    : "🟠";

                sb.AppendLine($"{pastille} {etiquette}*{Echapper(etat.Nom)} : {Echapper(libelleStatut)}*");
                sb.AppendLine($"— Touché : {Echapper(etat.Usage)}");

                if (etat.CodeHttp is not null || !string.IsNullOrWhiteSpace(etat.CodeErreur))
                {
                    sb.AppendLine($"— Réponse : {Echapper($"{etat.CodeHttp} {etat.CodeErreur}".Trim())}");
                }

                if (!string.IsNullOrWhiteSpace(etat.Detail))
                {
                    sb.AppendLine($"— Détail : {Echapper(etat.Detail)}");
                }

                if (etat.Statut == SchoolWebApp.Api.Services.Fournisseurs.StatutFournisseur.CreditEpuise)
                {
                    sb.AppendLine($"— Recharger : {Echapper(etat.LienFacturation)}");
                }
            }

            // OÙ, ET QUELLE CLÉ : la fin de la clé est celle que la console affiche (« …vQAA »), de quoi la retrouver
            // dans la liste sans jamais l'écrire.
            if (!string.IsNullOrWhiteSpace(etat.Environnement))
            {
                var ou = etat.Environnement == "PROD"
                    ? "production (mimia.fr)"
                    : "développement (API locale : user-secrets du PC)";
                var cle = string.IsNullOrWhiteSpace(etat.FinCle) ? string.Empty : $", clé …{etat.FinCle}";
                sb.AppendLine($"— Où : {Echapper(ou + cle)}");
            }

            sb.AppendLine($"— Le : {Echapper(ALHeureDeParis(etat.VerifieLe ?? DateTime.UtcNow))} \\(Paris\\)");

            return EnvoyerAsync(_contactToken, _contactChatId, sb.ToString());
        }

        /// <summary>
        /// Tronque un message trop long pour Telegram.
        ///
        /// LA LIMITE EST DE 4 096 CARACTÈRES, ET ELLE EST DURE : au-delà,
        /// Telegram refuse le message ENTIER — on n'aurait donc pas un message
        /// coupé, on n'aurait rien du tout, et personne ne remarque une alerte
        /// qui n'arrive pas. La marge couvre l'entête et l'échappement, qui
        /// peut doubler certains caractères.
        /// </summary>
        private static string Borner(string? message)
        {
            if (string.IsNullOrWhiteSpace(message)) return "—";
            if (message.Length <= 1500) return message;

            return message[..1500] + "\n[…] message tronqué, voir le courriel";
        }

        private static void AjouterParent(StringBuilder sb, Parent? parent)
        {
            if (parent is null)
            {
                sb.AppendLine("— Parent inconnu");
                return;
            }

            sb.AppendLine($"— Prénom : {Echapper(parent.Prenom)}");
            sb.AppendLine($"— Nom : {Echapper(parent.Nom)}");
            sb.AppendLine($"— Email : {Echapper(parent.Mail)}");
        }

        public Task NotifierTarifAsync(string fournisseur, string modele, IReadOnlyList<string> lignes)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"💶 *Tarif {Echapper(fournisseur)} mis à jour*");
            sb.AppendLine($"— Modèle : {Echapper(modele)}");
            foreach (var ligne in lignes) sb.AppendLine($"— {Echapper(ligne)}");
            sb.AppendLine("— Nos coûts utilisent ce prix dès maintenant, sur tout l'historique\\.");
            sb.AppendLine($"— Le : {Horodatage()}");

            return EnvoyerAsync(_contactToken, _contactChatId, sb.ToString());
        }

        public Task NotifierVeilleTarifsAsync(string fournisseur, string probleme)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"🟠 *Veille des tarifs {Echapper(fournisseur)}*");
            sb.AppendLine($"— {Echapper(probleme)}");
            sb.AppendLine("— Le dernier prix connu reste appliqué\\. À vérifier dans Administration › Anthropic / OpenAI / Gemini › Tarifs\\.");
            sb.AppendLine($"— Le : {Horodatage()}");

            return EnvoyerAsync(_contactToken, _contactChatId, sb.ToString());
        }

        public Task NotifierAnnalesAsync(string titre, IReadOnlyList<string> lignes)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"📚 *{Echapper(titre)}*");
            foreach (var ligne in lignes) sb.AppendLine($"— {Echapper(ligne)}");
            sb.AppendLine("— Administration › Les annales");
            sb.AppendLine($"— Le : {Horodatage()}");

            return EnvoyerAsync(_contactToken, _contactChatId, sb.ToString());
        }

        private static string Horodatage() =>
            Echapper($"{DateTime.UtcNow:dd/MM/yyyy} à {DateTime.UtcNow:HH:mm} UTC");

        /// <summary>
        /// Le fuseau des lecteurs de ces messages.
        ///
        /// Les autres alertes de ce service affichent l'heure UTC, en le
        /// disant. C'est honnête mais peu pratique : personne ne lit une
        /// notification sur son téléphone en retranchant deux heures de tête.
        ///
        /// Celle-ci affiche donc l'heure de Paris. Le mélange des deux dans
        /// le même canal est un défaut assumé, pas un oubli — aligner les
        /// quatre autres se fera d'un geste, quand il sera décidé.
        /// </summary>
        private static readonly TimeZoneInfo Fuseau = TrouverLeFuseau();

        private static TimeZoneInfo TrouverLeFuseau()
        {
            foreach (var identifiant in new[] { "Europe/Paris", "Romance Standard Time" })
            {
                try
                {
                    return TimeZoneInfo.FindSystemTimeZoneById(identifiant);
                }
                catch (TimeZoneNotFoundException) { }
                catch (InvalidTimeZoneException) { }
            }

            return TimeZoneInfo.Utc;
        }

        /// <summary>Une date UTC de la base, rendue lisible à Paris.</summary>
        private static string ALHeureDeParis(DateTime utc) =>
            TimeZoneInfo.ConvertTimeFromUtc(
                DateTime.SpecifyKind(utc, DateTimeKind.Utc), Fuseau)
                .ToString("dd/MM/yyyy à HH:mm");

        /// <summary>
        /// Échappe les caractères réservés de MarkdownV2.
        ///
        /// SANS ÇA, TELEGRAM REFUSE LE MESSAGE ENTIER. Un point dans une
        /// adresse électronique, un tiret dans un nom composé : le message
        /// part en 400 et l'alerte n'arrive jamais — silencieusement, puisque
        /// personne ne surveille l'absence d'un message.
        ///
        /// La barre oblique est échappée EN PREMIER : la traiter après aurait
        /// doublé les échappements qu'on vient de poser.
        /// </summary>
        private static string Echapper(string? s)
        {
            if (string.IsNullOrEmpty(s)) return "—";

            return s.Replace("\\", "\\\\")
                    .Replace("_", "\\_").Replace("*", "\\*").Replace("[", "\\[")
                    .Replace("]", "\\]").Replace("(", "\\(").Replace(")", "\\)")
                    .Replace("~", "\\~").Replace("`", "\\`")
                    .Replace(">", "\\>").Replace("#", "\\#").Replace("+", "\\+")
                    .Replace("-", "\\-").Replace("=", "\\=").Replace("|", "\\|")
                    .Replace("{", "\\{").Replace("}", "\\}").Replace(".", "\\.")
                    .Replace("!", "\\!");
        }

        /// <returns>Vrai si Telegram a accepté le message.</returns>
        private async Task<bool> EnvoyerAsync(string? jeton, string? salon, string texte)
        {
            // Non configuré : on se tait. C'est l'état normal en développement,
            // et ce n'est pas une panne — journaliser à chaque événement
            // remplirait les traces locales d'avertissements sans objet.
            if (string.IsNullOrWhiteSpace(jeton) || string.IsNullOrWhiteSpace(salon)) return false;

            try
            {
                var client = _fabrique.CreateClient(NomClientHttp);

                // Court : une alerte en retard ne sert à rien, et une alerte
                // qui traîne retiendrait le fil d'exécution qui l'a déclenchée.
                client.Timeout = TimeSpan.FromSeconds(10);

                var reponse = await PosterAsync(client, jeton, salon, texte, "MarkdownV2");
                if (reponse.IsSuccessStatusCode) return true;

                // Le corps de la réponse EST le diagnostic : Telegram y dit
                // « chat not found », « bot was blocked », ou quel caractère
                // a fait échouer le Markdown. Sans lui on ne saurait que
                // « ça n'a pas marché ».
                var corps = await reponse.Content.ReadAsStringAsync();

                // FILET DE SÉCURITÉ (23/11/2026) : UN CARACTÈRE OUBLIÉ NE DOIT
                // PLUS COÛTER L'ALERTE. Un point littéral non échappé dans la
                // veille des tarifs a fait rejeter 21 alertes en deux jours
                // (« Character '.' is reserved »), une à chaque démarrage. Quand
                // Telegram refuse la MISE EN FORME (« can't parse entities »),
                // le même message repart en texte brut : il arrive sans gras,
                // mais il arrive. Le refus reste journalisé en avertissement,
                // pour qu'on corrige la ligne fautive.
                if ((int)reponse.StatusCode == 400
                    && corps.Contains("can't parse entities", StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning(
                        "Telegram : mise en forme refusee, renvoi en texte brut — {Corps}", corps);

                    var brut = await PosterAsync(client, jeton, salon, EnTexteBrut(texte), null);
                    if (brut.IsSuccessStatusCode) return true;

                    corps = await brut.Content.ReadAsStringAsync();
                    reponse = brut;
                }

                _logger.LogError(
                    "Telegram : envoi refuse ({Statut}) — {Corps}",
                    (int)reponse.StatusCode, corps);
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Telegram : envoi impossible vers le salon {Salon}.", salon);
                return false;
            }
        }

        private static Task<HttpResponseMessage> PosterAsync(
            HttpClient client, string jeton, string salon, string texte, string? modeDeRendu)
        {
            var champs = new Dictionary<string, string>
            {
                ["chat_id"] = salon,
                ["text"] = texte,
            };
            if (modeDeRendu is not null) champs["parse_mode"] = modeDeRendu;

            return client.PostAsync(
                $"https://api.telegram.org/bot{jeton}/sendMessage",
                new FormUrlEncodedContent(champs));
        }

        /// <summary>
        /// Le message MarkdownV2 rendu lisible sans mise en forme.
        ///
        /// Un caractère précédé d'une barre oblique est gardé tel quel (c'est
        /// du texte) ; les marques de mise en forme NON échappées (* _ ~ ` |)
        /// sont retirées. Sans ça, le texte brut afficherait « \. » et
        /// « *Nouvel avis* » au lieu de « . » et « Nouvel avis ».
        /// </summary>
        private static string EnTexteBrut(string texte)
        {
            var sb = new StringBuilder(texte.Length);
            for (var i = 0; i < texte.Length; i++)
            {
                var c = texte[i];
                if (c == '\\' && i + 1 < texte.Length)
                {
                    sb.Append(texte[++i]);
                }
                else if (c is not ('*' or '_' or '~' or '`' or '|'))
                {
                    sb.Append(c);
                }
            }

            return sb.ToString();
        }
    }
}
