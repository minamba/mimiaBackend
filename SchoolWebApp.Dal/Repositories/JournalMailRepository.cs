using System.IO.Compression;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Repositories;
using SchoolWebApp.Domain.Services;

namespace SchoolWebApp.Dal.Repositories
{
    /// <summary>L'historique des courriels envoyés (06/12/2026). Voir <see cref="IJournalMailRepository"/>.</summary>
    public class JournalMailRepository : IJournalMailRepository
    {
        private readonly SchoolWebAppDatabaseContext _context;
        private readonly IStockageModelesMail? _stockage;
        private readonly ILogger<JournalMailRepository>? _logger;

        public JournalMailRepository(
            SchoolWebAppDatabaseContext context,
            IStockageModelesMail? stockage = null,
            ILogger<JournalMailRepository>? logger = null)
        {
            _context = context;
            _stockage = stockage;
            _logger = logger;
        }

        public static byte[] Compresser(string html)
        {
            using var sortie = new MemoryStream();
            using (var gzip = new GZipStream(sortie, CompressionLevel.Optimal, leaveOpen: true))
            {
                var octets = Encoding.UTF8.GetBytes(html);
                gzip.Write(octets, 0, octets.Length);
            }
            return sortie.ToArray();
        }

        public static string Decompresser(byte[] donnees)
        {
            using var entree = new MemoryStream(donnees);
            using var gzip = new GZipStream(entree, CompressionMode.Decompress);
            using var lecteur = new StreamReader(gzip, Encoding.UTF8);
            return lecteur.ReadToEnd();
        }

        private static string Couper(string? texte, int longueur)
        {
            var t = texte ?? string.Empty;
            return t.Length <= longueur ? t : t[..longueur];
        }

        public async Task NoterAsync(
            DateTime dateEnvoi, string destinataire, string sujet, string gabarit, bool enCopie, string? html,
            CancellationToken ct = default)
        {
            var adresse = Couper(destinataire?.Trim(), 320);
            if (adresse.Length == 0) return;

            var parentId = await _context.Parents.AsNoTracking()
                .Where(p => p.Mail == adresse)
                .Select(p => (int?)p.Id)
                .FirstOrDefaultAsync(ct);

            string? fichier = null;
            byte[]? contenu = null;
            if (!string.IsNullOrEmpty(html))
            {
                var compresse = Compresser(html);
                if (_stockage is { Pret: true })
                {
                    try
                    {
                        fichier = await _stockage.EcrireAsync(compresse, "historique.html.gz", ct);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        _logger?.LogWarning(ex, "Historique des mails : contenu garde en base (disque indisponible).");
                    }
                }

                if (fichier is null) contenu = compresse;
            }

            _context.JournalMails.Add(new JournalMail
            {
                DateEnvoi = dateEnvoi,
                Destinataire = adresse,
                ParentId = parentId,
                Sujet = Couper(sujet, 400),
                Gabarit = Couper(gabarit, 60),
                EnCopie = enCopie,
                Fichier = fichier,
                Contenu = contenu,
            });

            await _context.SaveChangesAsync(ct);
        }

        public async Task<(IReadOnlyList<LigneJournalMail> Lignes, int Total)> ListerAsync(
            string? recherche, DateTime? duUtc, DateTime? auUtc, int limite, CancellationToken ct = default)
        {
            var requete =
                from j in _context.JournalMails.AsNoTracking()
                join p in _context.Parents.AsNoTracking() on j.ParentId equals (int?)p.Id into parents
                from p in parents.DefaultIfEmpty()
                select new { j, Prenom = p != null ? p.Prenom : null, Nom = p != null ? p.Nom : null };

            if (duUtc is DateTime du) requete = requete.Where(x => x.j.DateEnvoi >= du);
            if (auUtc is DateTime au) requete = requete.Where(x => x.j.DateEnvoi < au);

            foreach (var mot in (recherche ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var m = mot;
                requete = requete.Where(x => x.j.Destinataire.Contains(m)
                                             || (x.Prenom != null && x.Prenom.Contains(m))
                                             || (x.Nom != null && x.Nom.Contains(m)));
            }

            var total = await requete.CountAsync(ct);
            var lignes = await requete
                .OrderByDescending(x => x.j.DateEnvoi).ThenByDescending(x => x.j.Id)
                .Take(Math.Clamp(limite, 1, 5000))
                .Select(x => new LigneJournalMail(
                    x.j.Id, x.j.DateEnvoi, x.j.Destinataire, x.j.ParentId, x.Prenom, x.Nom, x.j.Sujet, x.j.Gabarit, x.j.EnCopie))
                .ToListAsync(ct);

            return (lignes, total);
        }

        public async Task<string?> ContenuAsync(long id, CancellationToken ct = default)
        {
            var ligne = await _context.JournalMails.AsNoTracking()
                .Where(j => j.Id == id)
                .Select(j => new { j.Fichier, j.Contenu })
                .FirstOrDefaultAsync(ct);
            if (ligne is null) return null;

            var octets = ligne.Contenu;
            if (!string.IsNullOrEmpty(ligne.Fichier) && _stockage is not null)
                octets = await _stockage.LireAsync(ligne.Fichier, ct);

            return octets is { Length: > 0 } ? Decompresser(octets) : null;
        }

        public async Task<bool> SupprimerAsync(long id, CancellationToken ct = default)
        {
            var ligne = await _context.JournalMails.FirstOrDefaultAsync(j => j.Id == id, ct);
            if (ligne is null) return false;

            _context.JournalMails.Remove(ligne);
            await _context.SaveChangesAsync(ct);
            _stockage?.Supprimer(ligne.Fichier);
            return true;
        }

        public async Task<int> ToutSupprimerAsync(CancellationToken ct = default)
        {
            var fichiers = await _context.JournalMails.AsNoTracking()
                .Where(j => j.Fichier != null)
                .Select(j => j.Fichier!)
                .ToListAsync(ct);

            var nombre = await _context.JournalMails.ExecuteDeleteAsync(ct);
            foreach (var fichier in fichiers) _stockage?.Supprimer(fichier);
            return nombre;
        }
    }
}
