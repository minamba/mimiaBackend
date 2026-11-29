using Microsoft.Extensions.Caching.Memory;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.AnnalesExamens
{
    /// <summary>
    /// LA FICHE D'ANNALE D'UNE SÉANCE — Camara, le 29/11/2026 : « ça doit être proposé dans les 2, brevet blanc et
    /// brevet officiel ». Deux portes :
    /// - la séance d'une matière de BREVET BLANC ou BAC BLANC (son contrôle caché), quand son professeur l'y a déclaré
    ///   PRÊT (verdict du contrôle) : fiche de l'épreuve officielle de cette matière ;
    /// - la séance de PRÉPARATION D'UNE ÉPREUVE OFFICIELLE, quand son professeur l'a déclaré PRÊT pour elle.
    /// La fiche validée entre alors dans la séance, et le professeur propose des exercices type.
    ///
    /// L'ÉPREUVE DE LA MATIÈRE est celle que l'élève prépare vraiment (sa classe, ses spécialités, sa filière) : lue
    /// dans sa préparation d'examen, gardée une heure en mémoire (la séance la redemande à chaque tour).
    /// </summary>
    public class FichesAnnalesSeance
    {
        private static readonly TimeSpan Memoire = TimeSpan.FromHours(1);

        private readonly IAnnaleRepository _annales;
        private readonly IExamenRepository _examens;
        private readonly IMemoryCache _memoire;
        private readonly ILogger<FichesAnnalesSeance> _logger;

        public FichesAnnalesSeance(
            IAnnaleRepository annales, IExamenRepository examens, IMemoryCache memoire, ILogger<FichesAnnalesSeance> logger)
        {
            _annales = annales;
            _examens = examens;
            _memoire = memoire;
            _logger = logger;
        }

        /// <summary>Ce que reçoit le professeur : la fiche, l'examen qu'elle prépare (« Brevet », « Bac »…), et la porte.</summary>
        public sealed record FicheDeSeance(FicheAnnale Fiche, string Examen, string Epreuve, bool ExamenBlanc = true);

        /// <summary>La fiche d'une séance de préparation de l'épreuve officielle <paramref name="epreuveCode"/>, ou null.</summary>
        public async Task<FicheDeSeance?> PourEpreuveAsync(
            int eleveId, string? niveauCode, int matiereId, string epreuveCode, CancellationToken ct)
        {
            try
            {
                if (!await _annales.EstEpreuvePreteAsync(eleveId, epreuveCode, matiereId, ct)) return null;

                var fiche = await _annales.GetFicheValideeAsync(epreuveCode, ct);
                if (fiche is null) return null;

                var epreuve = await _examens.GetEpreuveApplicableAsync(niveauCode, epreuveCode, ct);
                return new FicheDeSeance(fiche, epreuve?.ExamenLibelle ?? "examen", epreuve?.Libelle ?? epreuveCode, ExamenBlanc: false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Fiche d'annale de l'epreuve {Epreuve} illisible.", epreuveCode);
                return null;
            }
        }

        /// <summary>
        /// La fiche de la séance du contrôle caché <paramref name="controleId"/>, ou null : pas un examen blanc, pas
        /// encore prêt, aucune épreuve de cette matière, aucune fiche validée.
        /// </summary>
        public async Task<FicheDeSeance?> PourControleAsync(
            int eleveId, string? niveauCode, int matiereId, int controleId, CancellationToken ct)
        {
            try
            {
                if (!await _annales.EstControleDExamenBlancPretAsync(eleveId, controleId, ct)) return null;

                var epreuve = await EpreuveDeLaMatiereAsync(eleveId, niveauCode, matiereId, ct);
                if (epreuve is null) return null;

                var fiche = await _annales.GetFicheValideeAsync(epreuve.Value.Code, ct);
                return fiche is null ? null : new FicheDeSeance(fiche, epreuve.Value.Examen, epreuve.Value.Libelle);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Fiche d'annale du controle {ControleId} illisible.", controleId);
                return null;
            }
        }

        private async Task<(string Code, string Examen, string Libelle)?> EpreuveDeLaMatiereAsync(
            int eleveId, string? niveauCode, int matiereId, CancellationToken ct)
        {
            var cle = $"annale-epreuve:{eleveId}:{niveauCode}:{matiereId}";
            if (_memoire.TryGetValue(cle, out (string, string, string)? connue)) return connue;

            var preparation = await _examens.GetPreparationExamenAsync(eleveId, niveauCode, ct);
            var epreuve = preparation?.Epreuves.FirstOrDefault(e => e.Matieres.Any(m => m.MatiereId == matiereId));
            (string, string, string)? trouvee = epreuve is null ? null : (epreuve.Code, epreuve.ExamenLibelle, epreuve.Libelle);

            _memoire.Set(cle, trouvee, Memoire);
            return trouvee;
        }
    }
}
