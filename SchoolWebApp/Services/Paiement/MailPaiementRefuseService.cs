using Microsoft.Extensions.Options;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;
using Stripe;

namespace SchoolWebApp.Api.Services.Paiement
{
    /// <summary>Ce qu'est devenu un courriel « Paiement refusé ».</summary>
    public enum ResultatMailRefus
    {
        Envoye,
        Echec,
        Eteint,
        SansAdresse,
        SansModele,
    }

    /// <summary>
    /// LE COURRIEL « PAIEMENT REFUSÉ » — Camara, le 04/12/2026 : envoyé tout seul au premier refus signalé par Stripe
    /// (webhook). Le texte est le template « Paiement refusé » d'Admin › Mails › Automatique. À la main, l'admin passe
    /// par le bouton « Mail » de la ligne du parent (fenêtre « Nouveau message du support »).
    ///
    /// CHAQUE ENVOI EST NOTÉ AU JOURNAL des courriels automatiques (`EnvoiAutomatique`, code PRELEVEMENT_REFUSE) :
    /// c'est lui que la colonne « État » lit pour dire « Mail envoyé » ou « Mail non envoyé ».
    /// </summary>
    public interface IMailPaiementRefuseService
    {
        /// <param name="facture">La facture refusée.</param>
        /// <param name="cle">La clé du journal : `facture:{id}` (un webhook rejoué ne renvoie pas).</param>
        Task<ResultatMailRefus> EnvoyerAsync(
            Parent parent, Invoice? facture, string cle, CancellationToken ct = default);

        /// <summary>
        /// LE MÊME COURRIEL ENVOYÉ À LA MAIN (Min's, 04/12/2026) : les 8 variables du courriel automatique pour CE parent,
        /// avec sa dernière facture Stripe ouverte (bouton « Régler maintenant » = sa page de paiement). Sans facture
        /// ouverte, le bouton mène à Mon compte › Forfait et `Avertissement` le dit à l'admin.
        /// </summary>
        Task<VariablesRefus> VariablesPourParentAsync(Parent parent, CancellationToken ct = default);
    }

    /// <summary>Les variables d'un parent, et ce que l'admin doit savoir avant d'envoyer.</summary>
    public record VariablesRefus(Dictionary<string, ValeurVariable> Variables, bool FactureOuverte, string? Avertissement);

    /// <summary>La dernière facture ouverte (impayée) d'un client Stripe, ou null.</summary>
    public interface IFacturesStripe
    {
        Task<Invoice?> DerniereFactureOuverteAsync(string clientStripe, CancellationToken ct = default);
    }

    public class FacturesStripe : IFacturesStripe
    {
        private readonly IOptions<OptionsStripe> _options;

        public FacturesStripe(IOptions<OptionsStripe> options) => _options = options;

        public async Task<Invoice?> DerniereFactureOuverteAsync(string clientStripe, CancellationToken ct = default)
        {
            var reglages = _options.Value;
            if (!reglages.EstConfigure || string.IsNullOrWhiteSpace(clientStripe)) return null;

            // Stripe rend les factures de la plus récente à la plus ancienne.
            var factures = await new InvoiceService(new StripeClient(reglages.CleSecrete)).ListAsync(
                new InvoiceListOptions { Customer = clientStripe, Status = "open", Limit = 10 },
                cancellationToken: ct);

            return factures.Data
                .Where(f => !string.IsNullOrWhiteSpace(f.HostedInvoiceUrl))
                .OrderByDescending(f => f.Created)
                .FirstOrDefault();
        }
    }

    public class MailPaiementRefuseService : IMailPaiementRefuseService
    {
        private readonly IAbonnementRepository _abonnements;
        private readonly IModeleMailRepository _modeles;
        private readonly IComposeurModeleMail _composeur;
        private readonly IServiceEmail _email;
        private readonly IEnvoiAutomatiqueRepository _envois;
        private readonly IOptions<OptionsStripe> _options;
        private readonly ILogger<MailPaiementRefuseService> _logger;
        private readonly IOptions<OptionsEmail>? _optionsEmail;
        private readonly IFacturesStripe? _factures;

        public MailPaiementRefuseService(
            IAbonnementRepository abonnements,
            IModeleMailRepository modeles,
            IComposeurModeleMail composeur,
            IServiceEmail email,
            IEnvoiAutomatiqueRepository envois,
            IOptions<OptionsStripe> options,
            ILogger<MailPaiementRefuseService> logger,
            IOptions<OptionsEmail>? optionsEmail = null,
            IFacturesStripe? factures = null)
        {
            _optionsEmail = optionsEmail;
            _factures = factures;
            _abonnements = abonnements;
            _modeles = modeles;
            _composeur = composeur;
            _email = email;
            _envois = envois;
            _options = options;
            _logger = logger;
        }

        public async Task<ResultatMailRefus> EnvoyerAsync(
            Parent parent, Invoice? facture, string cle, CancellationToken ct = default)
        {
            if (string.IsNullOrWhiteSpace(parent.Mail)) return ResultatMailRefus.SansAdresse;

            var modele = await _modeles.GetParCodeAsync(CodeModeleMail.PrelevementRefuse, ct);
            if (modele is null || string.IsNullOrWhiteSpace(modele.Sujet) || string.IsNullOrWhiteSpace(modele.Texte))
            {
                return ResultatMailRefus.SansModele;
            }

            // Éteint dans les templates : rien ne part.
            if (!modele.Actif) return ResultatMailRefus.Eteint;

            var etat = await _abonnements.GetEtatQuotaAsync(parent.Id, ct);
            var variables = Variables(parent, etat, facture, DateTime.UtcNow);

            // AU JOURNAL AVANT D'ENVOYER : une clé déjà prise (webhook rejoué) = déjà parti, on ne renvoie pas.
            var reservation = await _envois.ReserverAsync(CodeModeleMail.PrelevementRefuse, parent.Id, cle, DateTime.UtcNow, ct);
            if (reservation is null) return ResultatMailRefus.Envoye;

            bool parti;
            try
            {
                var pieces = await _modeles.GetPiecesAsync(modele.Id, ct);
                var courriel = _composeur.Composer(modele, pieces, variables);

                await using var session = _email.OuvrirSession();
                parti = await session.EnvoyerAsync(
                    parent.Mail!, courriel.Sujet, "diffusion", courriel.Valeurs, courriel.Images, courriel.Documents, null, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Courriel « Paiement refuse » : echec vers le parent {Parent}.", parent.Id);
                parti = false;
            }

            await _envois.MarquerAsync(
                reservation.Value, parti ? StatutEnvoiAutomatique.Envoye : StatutEnvoiAutomatique.Echec, ct);

            _logger.LogInformation(
                "Courriel « Paiement refuse » {Resultat} pour le parent {Parent} ({Origine}, facture {Facture}).",
                parti ? "envoye" : "en echec", parent.Id, "webhook", facture?.Id ?? "-");

            return parti ? ResultatMailRefus.Envoye : ResultatMailRefus.Echec;
        }

        /// <summary>Le temps laissé à Stripe pour lister les factures d'un parent (envoi et aperçu à la main).</summary>
        public TimeSpan DelaiStripe { get; init; } = TimeSpan.FromSeconds(5);

        public async Task<VariablesRefus> VariablesPourParentAsync(Parent parent, CancellationToken ct = default)
        {
            var etat = await _abonnements.GetEtatQuotaAsync(parent.Id, ct);

            Invoice? facture = null;
            string? avertissement = null;
            if (string.IsNullOrWhiteSpace(parent.StripeClientId))
            {
                avertissement = "Ce parent n’a pas de compte de paiement Stripe : aucune facture à régler.";
            }
            else
            {
                // STRIPE LENT OU EN PANNE (contrôle d'Ismail, 04/12/2026) : délai court, puis on retombe sur « sans facture »
                // (bouton vers le forfait + avertissement) au lieu de bloquer l'aperçu ou l'envoi de l'admin.
                using var delai = CancellationTokenSource.CreateLinkedTokenSource(ct);
                delai.CancelAfter(DelaiStripe);
                try
                {
                    facture = _factures is null ? null : await _factures.DerniereFactureOuverteAsync(parent.StripeClientId!, delai.Token);
                }
                catch (Exception ex) when (
                    ex is StripeException or HttpRequestException
                    || (ex is OperationCanceledException && !ct.IsCancellationRequested))
                {
                    _logger.LogWarning(ex, "Factures Stripe illisibles pour le parent {Parent}.", parent.Id);
                    facture = null;
                    avertissement = "Les factures Stripe de ce parent n’ont pas pu être lues (Stripe indisponible ou trop lent).";
                }
            }

            if (facture is null)
            {
                avertissement = (avertissement ?? "Aucune facture impayée (ouverte) chez Stripe pour ce parent.")
                                + " Le bouton « Régler maintenant » mènera à Mon compte › Forfait, sans montant à régler.";
            }

            // Le jour du refus : celui où l'impayé s'est ouvert, sinon aujourd'hui.
            var variables = Variables(parent, etat, facture, etat?.ImpayeDepuis ?? DateTime.UtcNow);
            return new VariablesRefus(variables, facture is not null, avertissement);
        }

        /// <summary>LES 8 VARIABLES, UN SEUL CODE pour l'envoi automatique et l'envoi à la main.</summary>
        private Dictionary<string, ValeurVariable> Variables(Parent parent, EtatQuota? etat, Invoice? facture, DateTime refusUtc)
        {
            static string Jour(DateTime utc) => HeureFrance.Locale(utc).ToString("dd/MM/yyyy");

            var prochaine = facture?.NextPaymentAttempt is DateTime suivante
                ? $"Une nouvelle tentative de prélèvement aura lieu automatiquement le {Jour(suivante)} ; si elle passe, tout reprend de soi-même."
                : "Aucune nouvelle tentative automatique n’est prévue : le règlement se fait depuis le bouton ci-dessous.";

            // À L'ÉCHÉANCE, LES SÉANCES SONT SUSPENDUES (option A) ; en milieu de période, la période payée continue.
            var suspendu = etat is null || etat.PeriodeFin <= DateTime.UtcNow;
            var situation = suspendu
                ? "Les séances de vos enfants sont suspendues jusqu’au règlement. Dès que le paiement passe, "
                  + "elles reprennent aussitôt, avec les heures du nouveau mois."
                : $"Rien n’est coupé pour l’instant : vos heures restent disponibles jusqu’au {Jour(etat!.PeriodeFin)}. "
                  + "Sans règlement d’ici là, les séances seront suspendues à cette date.";

            // « METTRE MA CARTE À JOUR » (Camara, 04/12/2026) : par `/connexion?suite=` — déjà connecté, le parent arrive
            // droit sur l'onglet Forfait ; sinon il se connecte, puis y arrive.
            var site = (_optionsEmail?.Value.UrlSite ?? "https://mimia.fr").TrimEnd('/');
            var forfait = LienForfait(site);
            var reglement = !string.IsNullOrWhiteSpace(facture?.HostedInvoiceUrl) ? facture!.HostedInvoiceUrl! : forfait;

            var variables = new Dictionary<string, ValeurVariable>
            {
                ["prenom"] = new(parent.Prenom?.Trim() ?? string.Empty),
                ["formule"] = new(etat?.OffreLibelle ?? "Mimia"),
                ["montant"] = new(facture is null ? "votre mensualité" : Euros(facture.AmountDue)),
                ["dateRefus"] = new(Jour(refusUtc)),
                ["situation"] = new(situation),
                ["prochaineTentative"] = new(prochaine),
                ["lienReglement"] = new("régler maintenant", reglement),
                ["lienForfait"] = new("Mon compte › Forfait", forfait),
            };

            return variables;
        }

        /// <summary>Les variables propres à ce courriel (hors `prenom`) : un template qui en emploie une est « Paiement refusé ».</summary>
        public static readonly string[] ClesPropres =
            ["formule", "montant", "dateRefus", "situation", "prochaineTentative", "lienReglement", "lienForfait"];

        /// <summary>Le template emploie-t-il une variable du courriel « Paiement refusé » ?</summary>
        public static bool Emploie(params string?[] textes) =>
            textes.Any(t => !string.IsNullOrEmpty(t) && ClesPropres.Any(c =>
                System.Text.RegularExpressions.Regex.IsMatch(t, @"\{\{\s*" + c + @"\s*\}\}")));

        /// <summary>L'onglet Forfait du parent, en passant par la connexion s'il n'est pas connecté.</summary>
        public static string LienForfait(string site) =>
            $"{site.TrimEnd('/')}/connexion?suite={Uri.EscapeDataString("/profil?onglet=forfait")}";

        public static string Euros(long centimes) => $"{centimes / 100m:0.00} €".Replace('.', ',');
    }
}
