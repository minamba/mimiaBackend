using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.Notifications
{
    /// <summary>
    /// UN SEUL COURRIEL NON TRANSACTIONNEL PAR PARENT ET PAR 24 H GLISSANTES — Min's, le 13/12/2026 (oui 7231, point 3).
    /// Demandé par chaque courriel automatique « marketing » juste avant son envoi. Les règles sont dans
    /// <see cref="PlafondMarketing"/> (sans base, testées) ; ici, seulement la lecture du journal et des objets des modèles
    /// transactionnels (modifiables depuis l'écran, donc relus, une fois par passage).
    /// </summary>
    public interface IPlafondMarketing
    {
        /// <summary>
        /// L'heure du courriel non transactionnel déjà parti dans les 24 h, ou null si l'envoi est permis.
        /// `objetsIgnores` : objets qui ne comptent pas pour CET envoi.
        /// </summary>
        Task<DateTime?> DejaServiAsync(
            int parentId, string mail, DateTime maintenantUtc, IReadOnlyCollection<string>? objetsIgnores = null,
            CancellationToken ct = default);

        /// <summary>Les avertissements de l'écran d'envoi (point 6) pour ces destinataires et ce modèle.</summary>
        Task<IReadOnlyList<AvertissementEnvoi>> AvertissementsAsync(
            IReadOnlyList<(int? ParentId, string Mail, string? Prenom)> destinataires, string? sujetModele,
            DateTime maintenantUtc, CancellationToken ct = default);
    }

    public class PlafondMarketingService : IPlafondMarketing
    {
        private readonly IEnvoiAutomatiqueRepository _envois;
        private readonly IModeleMailRepository _modeles;
        private List<string>? _transactionnels;

        public PlafondMarketingService(IEnvoiAutomatiqueRepository envois, IModeleMailRepository modeles)
        {
            _envois = envois;
            _modeles = modeles;
        }

        public async Task<DateTime?> DejaServiAsync(
            int parentId, string mail, DateTime maintenantUtc, IReadOnlyCollection<string>? objetsIgnores = null,
            CancellationToken ct = default)
        {
            var transactionnels = await PrefixesTransactionnelsAsync(ct);
            var recus = await _envois.GetMailsRecusAsync(
                parentId, mail, maintenantUtc.AddHours(-PlafondMarketing.FenetreHeures), ct);

            var ignores = objetsIgnores?.Select(PlafondMarketing.PrefixeObjet).ToList();
            return PlafondMarketing.DernierQuiCompte(recus, maintenantUtc, transactionnels, ignores);
        }

        public async Task<IReadOnlyList<AvertissementEnvoi>> AvertissementsAsync(
            IReadOnlyList<(int? ParentId, string Mail, string? Prenom)> destinataires, string? sujetModele,
            DateTime maintenantUtc, CancellationToken ct = default)
        {
            if (destinataires.Count == 0) return [];

            var transactionnels = await PrefixesTransactionnelsAsync(ct);
            var recus = await _envois.GetMailsRecusParParentsAsync(
                destinataires.Where(d => d.ParentId is > 0).Select(d => d.ParentId!.Value).ToList(),
                destinataires.Select(d => d.Mail).ToList(),
                maintenantUtc.AddHours(-PlafondMarketing.FenetreHeures),
                PlafondMarketing.PrefixeObjet(sujetModele),
                ct);

            return PlafondMarketing.Avertissements(destinataires, recus, sujetModele, maintenantUtc, transactionnels);
        }

        private async Task<List<string>> PrefixesTransactionnelsAsync(CancellationToken ct)
        {
            if (_transactionnels is not null) return _transactionnels;

            var liste = new List<string>();
            foreach (var code in PlafondMarketing.CodesTransactionnels)
            {
                var modele = await _modeles.GetParCodeAsync(code, ct);
                var prefixe = PlafondMarketing.PrefixeObjet(modele?.Sujet);
                if (prefixe.Length > 0) liste.Add(prefixe);
            }

            _transactionnels = liste;
            return liste;
        }
    }
}
