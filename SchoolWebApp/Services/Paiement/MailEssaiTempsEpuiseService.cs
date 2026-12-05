using Microsoft.Extensions.Options;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.Paiement
{
    /// <summary>Ce qu'est devenu un courriel « temps d'essai épuisé ».</summary>
    public enum ResultatEssaiTempsEpuise
    {
        Envoye,
        Echec,
        Eteint,
        SansModele,
        /// <summary>Déjà reçu (ou « Période d’essai »), formule payante, adresse absente ou bannie.</summary>
        NonConcerne,
        /// <summary>Le parent a déjà utilisé ESSAI10 : rien ne part.</summary>
        CodeDejaUtilise,
    }

    /// <summary>
    /// LA FIN D'ESSAI QUAND LE TEMPS EST ÉPUISÉ — Min's, le 05/12/2026 (Telegram 4622) : dès qu'il reste 3 minutes ou moins
    /// (0 compris) au temps d'essai, le parent reçoit tout seul le template « Fin d’essai : temps épuisé » d'Admin › Mails ›
    /// Automatique, avec le code ESSAI10 mis en valeur (bloc de <see cref="BlocCodePromo"/>). Textes de Slimane
    /// (livraisons/2026-12-05_mail-fin-essai-temps-epuise/messages.md).
    ///
    /// RÈGLES :
    /// - déclenché par le décompte du temps de séance (`AbonnementRepository.ImputerAsync`, fin de forfait), envoyé en
    ///   arrière-plan par la file des alertes de quota : aucun délai ni appel au modèle dans le tour de l'élève ;
    /// - une seule fois par parent : journal des envois (clé `parent:{id}`, index unique) ; un seul courriel de fin d'essai
    ///   (pas après « Période d’essai », et l'inverse) ;
    /// - rien si le parent a une formule payante ou a déjà utilisé ESSAI10 ;
    /// - le courriel est un courriel de SERVICE (à tous) ; le bloc ESSAI10 seulement si le parent a accepté les offres
    ///   (<see cref="BlocSansConsentement"/>), et seulement si ESSAI10 est actif, non expiré et utilisable par ce parent ;
    /// - le template est ÉTEINT au déploiement : rien ne part tant que Min's ne l'a pas allumé.
    /// </summary>
    public interface IMailEssaiTempsEpuiseService
    {
        Task<ResultatEssaiTempsEpuise> EnvoyerAsync(int parentId, CancellationToken ct = default);
    }

    public class MailEssaiTempsEpuiseService : IMailEssaiTempsEpuiseService
    {
        /// <summary>Le code promo mis en valeur (table CodePromo, Admin › Codes promo).</summary>
        public const string CodeEssai = "ESSAI10";

        /// <summary>
        /// L'INTERRUPTEUR DU CONSENTEMENT (question 4623 à Min's) : faux = le bloc ESSAI10 seulement pour le parent qui a
        /// accepté les offres (même règle que la case « Promotion ») ; vrai = le bloc pour tous.
        /// </summary>
        public static bool BlocSansConsentement { get; set; } = false;

        /// <summary>`{{lienSupport}}` : l'adresse du support, cliquable (mailto) dans le corps du courriel (v2, Ismail).</summary>
        public static readonly ValeurVariable LienSupport = new("support@mimia.fr", "mailto:support@mimia.fr");

        private readonly IModeleMailRepository _modeles;
        private readonly IEnvoiAutomatiqueRepository _envois;
        private readonly ICodePromoMail _codes;
        private readonly ICodesPromoRepository _table;
        private readonly IComposeurModeleMail _composeur;
        private readonly IServiceEmail _email;
        private readonly IOptions<OptionsEmail> _optionsEmail;
        private readonly ILogger<MailEssaiTempsEpuiseService> _logger;

        public MailEssaiTempsEpuiseService(
            IModeleMailRepository modeles,
            IEnvoiAutomatiqueRepository envois,
            ICodePromoMail codes,
            ICodesPromoRepository table,
            IComposeurModeleMail composeur,
            IServiceEmail email,
            IOptions<OptionsEmail> optionsEmail,
            ILogger<MailEssaiTempsEpuiseService> logger)
        {
            _modeles = modeles;
            _envois = envois;
            _codes = codes;
            _table = table;
            _composeur = composeur;
            _email = email;
            _optionsEmail = optionsEmail;
            _logger = logger;
        }

        public async Task<ResultatEssaiTempsEpuise> EnvoyerAsync(int parentId, CancellationToken ct = default)
        {
            var modele = await _modeles.GetParCodeAsync(CodeModeleMail.EssaiTempsEpuise, ct);
            if (modele is null || string.IsNullOrWhiteSpace(modele.Sujet) || string.IsNullOrWhiteSpace(modele.Texte))
            {
                return ResultatEssaiTempsEpuise.SansModele;
            }

            // Éteint dans les templates (jusqu'au « oui » de Min's sur l'aperçu) : rien ne part.
            if (!modele.Actif) return ResultatEssaiTempsEpuise.Eteint;

            var destinataire = await _envois.GetEssaiTempsEpuiseAsync(parentId, ct);
            if (destinataire is null) return ResultatEssaiTempsEpuise.NonConcerne;

            var (promo, utilisable) = await CodeAsync(parentId, ct);
            if (utilisable == Utilisable.DejaUtilise) return ResultatEssaiTempsEpuise.CodeDejaUtilise;

            var avecBloc = utilisable == Utilisable.Oui
                           && (BlocSansConsentement
                               || !await _envois.EstDesabonneAsync(parentId, CategorieDesabonnement.Diffusion, ct));

            // AU JOURNAL AVANT D'ENVOYER : une clé déjà prise (deux décomptes en même temps, redémarrage) = déjà parti.
            var reservation = await _envois.ReserverAsync(
                CodeModeleMail.EssaiTempsEpuise, parentId, $"parent:{parentId}", DateTime.UtcNow, ct);
            if (reservation is null) return ResultatEssaiTempsEpuise.NonConcerne;

            bool parti;
            try
            {
                var site = (_optionsEmail.Value.UrlSite ?? "https://mimia.fr").TrimEnd('/');
                var variables = Variables(destinataire, site, avecBloc ? promo : null);

                var pieces = await _modeles.GetPiecesAsync(modele.Id, ct);
                var courriel = _composeur.Composer(modele, pieces, variables);

                if (avecBloc && BlocCodePromo.Actif(CodeEssai, CodeModeleMail.EssaiTempsEpuise, modele.Sujet, modele.Titre, modele.Texte))
                {
                    BlocCodePromo.Inserer(courriel.Valeurs, BlocCodePromo.Composer(CodeModeleMail.EssaiTempsEpuise, promo!, site));
                }

                await using var session = _email.OuvrirSession();
                parti = await session.EnvoyerAsync(
                    destinataire.Mail, courriel.Sujet, "diffusion", courriel.Valeurs, courriel.Images, courriel.Documents, null, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Courriel « temps d'essai epuise » : echec vers le parent {Parent}.", parentId);
                parti = false;
            }

            // EN ÉCHEC, LA CLÉ `parent:{id}` EST RENDUE (v2, Ismail) : la ligne reste au journal (statut Echec), mais le
            // prochain décompte sous 3 minutes peut retenter. Les retentatives s'arrêtent d'elles-mêmes : plus de décompte
            // une fois l'essai à 0.
            if (parti) await _envois.MarquerAsync(reservation.Value, StatutEnvoiAutomatique.Envoye, ct);
            else await _envois.LibererApresEchecAsync(reservation.Value, ct);

            _logger.LogInformation(
                "Courriel « temps d'essai epuise » {Resultat} pour le parent {Parent} ({Bloc}).",
                parti ? "envoye" : "en echec", parentId, avecBloc ? "avec ESSAI10" : "sans bloc");

            return parti ? ResultatEssaiTempsEpuise.Envoye : ResultatEssaiTempsEpuise.Echec;
        }

        private enum Utilisable { Oui, Non, DejaUtilise }

        /// <summary>
        /// ESSAI10 lu dans la table CodePromo : ses 4 variables s'il est actif et non expiré, et s'il peut servir à CE parent.
        /// Éteint, expiré, absent ou illisible : pas de bloc (tracé). Déjà utilisé par lui : rien ne part.
        /// </summary>
        private async Task<(Dictionary<string, ValeurVariable>? Promo, Utilisable Utilisable)> CodeAsync(int parentId, CancellationToken ct)
        {
            var (variables, refus, code) = await _codes.VariablesAsync(CodeEssai, ct);
            if (variables is null || code is null)
            {
                _logger.LogWarning("Courriel « temps d'essai epuise » sans bloc pour le parent {Parent} : {Refus}", parentId, refus);
                return (null, Utilisable.Non);
            }

            if (await _table.DejaUtiliseAsync(code.Id, parentId, ct)) return (null, Utilisable.DejaUtilise);

            var exclusion = await _codes.ExclusionAsync(code, parentId, ct);
            if (exclusion is not null)
            {
                _logger.LogInformation(
                    "Courriel « temps d'essai epuise » sans bloc pour le parent {Parent} : {Exclusion}.", parentId, exclusion);
                return (null, Utilisable.Non);
            }

            return (variables, Utilisable.Oui);
        }

        /// <summary>
        /// `{{prenom}}`, `{{lienTarifs}}` et, avec le bloc, les 4 variables du code (un texte qui les emploie les remplit).
        /// Sans bloc, elles valent vide : jamais de `{{code_promo}}` brut ni de remise dans un courriel de service.
        /// </summary>
        public static Dictionary<string, ValeurVariable> Variables(
            DestinataireAutomatique destinataire, string site, IReadOnlyDictionary<string, ValeurVariable>? promo)
        {
            var variables = new Dictionary<string, ValeurVariable>
            {
                ["prenom"] = new(destinataire.Prenom?.Trim() ?? string.Empty),
                ["lienTarifs"] = new("voir les formules", $"{site.TrimEnd('/')}/tarifs"),
                ["lienSupport"] = LienSupport,
            };

            foreach (var cle in CodePromoMail.Cles)
            {
                variables[cle] = promo is not null && promo.TryGetValue(cle, out var v) ? v : new(string.Empty);
            }

            return variables;
        }
    }
}
