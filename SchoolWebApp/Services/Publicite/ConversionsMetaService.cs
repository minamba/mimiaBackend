using System.Net.Http.Json;
using Microsoft.Extensions.Options;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.Publicite
{
    /// <summary>
    /// Réglages de l'API Conversions de Meta (01/12/2026). Le JETON est un secret : il vient de la configuration
    /// (<c>Meta__JetonConversions</c> dans le docker-compose du VPS) et n'est jamais écrit dans le code ni journalisé.
    /// </summary>
    public sealed class OptionsMeta
    {
        public const string Section = "Meta";

        /// <summary>L'ensemble de données « Mimia » (public).</summary>
        public string PixelId { get; set; } = "1898042934952982";

        /// <summary>Le jeton d'accès de l'API Conversions. Absent : rien ne part.</summary>
        public string? JetonConversions { get; set; }

        /// <summary>Version de l'API Graph. Une version a environ deux ans de vie : à relever si Meta la retire.</summary>
        public string VersionGraph { get; set; } = "v24.0";

        /// <summary>Le code « Évènements de test » du Gestionnaire d'évènements, pour vérifier sans fausser les chiffres.</summary>
        public string? CodeTest { get; set; }

        public bool EstConfigure => !string.IsNullOrWhiteSpace(JetonConversions) && !string.IsNullOrWhiteSpace(PixelId);
    }

    public interface IConversionsMetaService
    {
        /// <summary>L'essai gratuit vient de s'ouvrir pour ce parent.</summary>
        Task EssaiOuvertAsync(int parentId, CancellationToken ct = default);

        /// <summary>Un abonnement vient d'être ouvert après paiement (<paramref name="identifiant"/> : la session Stripe).</summary>
        Task AbonnementOuvertAsync(int parentId, string identifiant, decimal montant, string devise, string? offre, CancellationToken ct = default);
    }

    /// <summary>
    /// LES CONVERSIONS META, ENVOYÉES PAR LE SERVEUR — voir <see cref="ConversionsMeta"/>. Rien ne part sans l'interrupteur
    /// des Modes, sans jeton, ou sans repère enregistré (le parent n'avait pas accepté la publicité). Un échec ne remonte
    /// JAMAIS : ni l'essai ni le paiement du parent ne dépendent de Meta.
    /// </summary>
    public sealed class ConversionsMetaService : IConversionsMetaService
    {
        private readonly HttpClient _http;
        private readonly IRepereMetaRepository _reperes;
        private readonly IReglageRepository _reglages;
        private readonly OptionsMeta _options;
        private readonly ILogger<ConversionsMetaService> _logger;

        public ConversionsMetaService(
            HttpClient http, IRepereMetaRepository reperes, IReglageRepository reglages,
            IOptions<OptionsMeta> options, ILogger<ConversionsMetaService> logger)
        {
            _http = http;
            _reperes = reperes;
            _reglages = reglages;
            _options = options.Value;
            _logger = logger;
        }

        public async Task EssaiOuvertAsync(int parentId, CancellationToken ct = default)
        {
            try
            {
                var repere = await RepereSiPermisAsync(parentId, ct);
                if (repere is null || repere.EssaiEnvoyeLe is not null) return;

                var evenement = ConversionsMeta.Evenement(ConversionsMeta.Essai, ConversionsMeta.IdentifiantEssai(parentId), repere, DateTime.UtcNow);
                if (await EnvoyerAsync(evenement, ct))
                {
                    await _reperes.MarquerEssaiEnvoyeAsync(parentId, ct);
                    _logger.LogInformation("Conversion Meta {Evenement} envoyee (parent {ParentId}).", ConversionsMeta.Essai, parentId);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Conversion Meta {Evenement} non envoyee (parent {ParentId}).", ConversionsMeta.Essai, parentId);
            }
        }

        public async Task AbonnementOuvertAsync(
            int parentId, string identifiant, decimal montant, string devise, string? offre, CancellationToken ct = default)
        {
            try
            {
                var repere = await RepereSiPermisAsync(parentId, ct);
                if (repere is null) return;

                var evenement = ConversionsMeta.Evenement(
                    ConversionsMeta.Abonnement, identifiant, repere, DateTime.UtcNow, montant, devise, offre);
                if (await EnvoyerAsync(evenement, ct))
                {
                    // Le repère a servi : on ne garde rien sans raison.
                    await _reperes.SupprimerAsync(parentId, ct);
                    _logger.LogInformation("Conversion Meta {Evenement} envoyee (parent {ParentId}).", ConversionsMeta.Abonnement, parentId);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Conversion Meta {Evenement} non envoyee (parent {ParentId}).", ConversionsMeta.Abonnement, parentId);
            }
        }

        /// <summary>
        /// PLUS DE SILENCE (04/12/2026) : « 0 événement serveur » ne disait pas POURQUOI. Chaque refus laisse maintenant
        /// une ligne au journal (sans secret ni donnée personnelle) : jeton absent, interrupteur éteint, ou pas de repère.
        /// </summary>
        private async Task<RepereMeta?> RepereSiPermisAsync(int parentId, CancellationToken ct)
        {
            if (!_options.EstConfigure)
            {
                _logger.LogWarning("Conversion Meta non envoyee (parent {ParentId}) : jeton Meta__JetonConversions absent.", parentId);
                return null;
            }
            if (!await _reglages.EstActifAsync(ConversionsMeta.Reglage, ConversionsMeta.ActifParDefaut, ct))
            {
                _logger.LogWarning("Conversion Meta non envoyee (parent {ParentId}) : interrupteur {Reglage} eteint dans les Modes.",
                    parentId, ConversionsMeta.Reglage);
                return null;
            }
            var repere = await _reperes.GetAsync(parentId, ct);
            if (repere is null)
                _logger.LogInformation("Conversion Meta non envoyee (parent {ParentId}) : aucun repere publicitaire.", parentId);
            return repere;
        }

        /// <summary>Un essai, puis un second en cas d'échec ; ensuite on laisse tomber (trace au journal).</summary>
        private async Task<bool> EnvoyerAsync(Dictionary<string, object> evenement, CancellationToken ct)
        {
            var corps = new Dictionary<string, object> { ["data"] = new[] { evenement } };
            if (!string.IsNullOrWhiteSpace(_options.CodeTest)) corps["test_event_code"] = _options.CodeTest!;

            // Le jeton voyage en paramètre de la requête, comme Meta le documente ; il n'est jamais journalisé.
            var adresse = $"https://graph.facebook.com/{_options.VersionGraph}/{_options.PixelId}/events"
                + $"?access_token={Uri.EscapeDataString(_options.JetonConversions!)}";

            for (var tentative = 1; tentative <= 2; tentative++)
            {
                try
                {
                    using var reponse = await _http.PostAsJsonAsync(adresse, corps, ct);
                    if (reponse.IsSuccessStatusCode) return true;

                    var detail = await reponse.Content.ReadAsStringAsync(ct);
                    _logger.LogWarning(
                        "API Conversions Meta : HTTP {Code} (tentative {Tentative}) : {Detail}",
                        (int)reponse.StatusCode, tentative, detail.Length > 500 ? detail[..500] : detail);

                    // Une requête refusée (jeton, format) ne passera pas mieux une seconde fois.
                    if ((int)reponse.StatusCode is >= 400 and < 500) return false;
                }
                catch (HttpRequestException ex)
                {
                    _logger.LogWarning("API Conversions Meta injoignable (tentative {Tentative}) : {Message}", tentative, ex.Message);
                }
                catch (TaskCanceledException) when (!ct.IsCancellationRequested)
                {
                    _logger.LogWarning("API Conversions Meta : delai depasse (tentative {Tentative}).", tentative);
                }

                if (tentative == 1) await Task.Delay(TimeSpan.FromSeconds(2), ct);
            }

            return false;
        }
    }
}
