using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using SchoolWebApp.Domain.Services;

namespace SchoolWebApp.Dal.Stockage
{
    /// <summary>
    /// LES PDF DES ANNALES (29/11/2026) : <c>{disque des cours de contrôle}/annales/{année}/{guid}.pdf</c>. Aucun
    /// montage à ajouter : le disque des cours de contrôle est déjà monté et marqué ; le sous-dossier est créé ici.
    ///
    /// LA PURGE DES COURS DE CONTRÔLE N'Y TOUCHE PAS : ses orphelins sont des dossiers aux noms NUMÉRIQUES (l'identifiant
    /// d'un élève) ; « annales » n'en est pas un (voir le test <c>StockageAnnalesTests</c>).
    /// </summary>
    public class StockageAnnalesDisque : IStockageAnnales
    {
        public const string SousDossier = "annales";

        private readonly string _racine;
        private readonly string _racineMarque;
        private readonly ILogger<StockageAnnalesDisque> _logger;

        public StockageAnnalesDisque(IConfiguration configuration, ILogger<StockageAnnalesDisque> logger)
        {
            _logger = logger;

            var configure = configuration["Stockage:CoursControles"];
            _racineMarque = Path.GetFullPath(string.IsNullOrWhiteSpace(configure)
                ? Path.Combine(AppContext.BaseDirectory, "stockage", "cours-controles")
                : configure);
            _racine = Path.Combine(_racineMarque, SousDossier);
        }

        public bool Pret => File.Exists(Path.Combine(_racineMarque, StockagePlanchesDisque.Marque));

        public bool Preparer()
        {
            if (!Pret)
            {
                _logger.LogWarning(
                    "Stockage des annales NON PRET : marque {Marque} absente de {Racine}.", StockagePlanchesDisque.Marque, _racineMarque);
                return false;
            }

            try
            {
                if (!Directory.Exists(_racine))
                {
                    Directory.CreateDirectory(_racine);
                    _logger.LogInformation("Dossier des annales cree : {Racine}.", _racine);
                }

                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Dossier des annales impossible a creer : {Racine}.", _racine);
                return false;
            }
        }

        public async Task<string> EcrireAsync(int annee, byte[] donnees, string nom, CancellationToken ct = default)
        {
            if (donnees.Length == 0) throw new ArgumentException("Fichier vide.", nameof(donnees));
            if (!Preparer()) throw new IOException("Stockage des annales non pret.");

            var extension = Path.GetExtension(nom);
            if (extension.Length > 10 || extension.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '.')) extension = ".pdf";

            var relatif = Path.Combine(annee.ToString(), $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}");
            var cible = Chemin(relatif);
            Directory.CreateDirectory(Path.GetDirectoryName(cible)!);

            var temporaire = cible + ".ecriture";
            await File.WriteAllBytesAsync(temporaire, donnees, ct);
            File.Move(temporaire, cible, overwrite: true);

            return relatif;
        }

        public async Task<byte[]?> LireAsync(string cheminRelatif, CancellationToken ct = default)
        {
            try
            {
                var chemin = Chemin(cheminRelatif);
                return File.Exists(chemin) ? await File.ReadAllBytesAsync(chemin, ct) : null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "PDF d'annale illisible : {Chemin}.", cheminRelatif);
                return null;
            }
        }

        public void Supprimer(string? cheminRelatif)
        {
            if (string.IsNullOrWhiteSpace(cheminRelatif)) return;

            try
            {
                var chemin = Chemin(cheminRelatif);
                if (File.Exists(chemin)) File.Delete(chemin);

                // Le dossier de l'année part avec son dernier PDF.
                var dossier = Path.GetDirectoryName(chemin);
                if (dossier is not null && dossier.Length > _racine.Length && Directory.Exists(dossier)
                    && !Directory.EnumerateFileSystemEntries(dossier).Any())
                {
                    Directory.Delete(dossier);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "PDF d'annale non efface : {Chemin}.", cheminRelatif);
            }
        }

        private string Chemin(string cheminRelatif)
        {
            var complet = Path.GetFullPath(Path.Combine(_racine, cheminRelatif));
            var racine = _racine.EndsWith(Path.DirectorySeparatorChar) ? _racine : _racine + Path.DirectorySeparatorChar;
            if (!complet.StartsWith(racine, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Chemin hors du dossier des annales.");
            }

            return complet;
        }
    }
}
