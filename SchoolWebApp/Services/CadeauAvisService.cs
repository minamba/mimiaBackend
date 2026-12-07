using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services
{
    /// <summary>Ce qu'est devenu le cadeau d'un avis.</summary>
    public enum ResultatCadeauAvis
    {
        /// <summary>60 minutes ajoutées au forfait.</summary>
        Credite,
        /// <summary>Compte sans abonnement en cours : rien d'ajouté, la ligne reste « en attente » dans Admin › Avis.</summary>
        EnAttente,
        /// <summary>Le parent a déjà eu son cadeau (ou avait un avis avant la mise en ligne) : rien.</summary>
        DejaDonne,
    }

    /// <summary>
    /// L'HEURE OFFERTE POUR UN AVIS — Min's, le 07/12/2026 (Telegram 5256) : « c'est à l'écriture du PREMIER commentaire
    /// que le cadeau est offert, pas à la modification du commentaire ni s'il supprime et recrée un commentaire ».
    ///
    /// - une seule fois par parent, pour toujours : la ligne `CadeauAvis` (index unique sur le parent) est posée AVANT le
    ///   crédit, et survit à l'avis ; un 2e dépôt simultané bute sur l'index et ne donne rien ;
    /// - le crédit passe par `AjusterHeuresAsync`, le MÊME chemin que « Ajuster les heures » (ligne Recharge à 0 €, motif
    ///   « Cadeau avis client ») ;
    /// - quelle que soit la note, avant toute relecture (obligation légale : récompense quel que soit l'avis) ;
    /// - compte sans abonnement en cours : pas d'erreur, la ligne reste `EnAttente`, journalisée et visible dans
    ///   Admin › Avis, où « Créditer l'heure » la reprend plus tard ;
    /// - le courriel AVIS_CADEAU part juste après le crédit ; son échec est journalisé et ne reprend jamais l'heure.
    /// </summary>
    public interface ICadeauAvisService
    {
        /// <summary>À appeler quand un parent vient de CRÉER son avis (pas quand il le modifie).</summary>
        Task<ResultatCadeauAvis> OffrirAsync(int parentId, CancellationToken ct = default);

        /// <summary>Admin › Avis : retente le crédit du cadeau resté en attente de l'auteur de cet avis. Vrai si l'heure a été ajoutée.</summary>
        Task<bool> CrediterEnAttenteAsync(int avisId, CancellationToken ct = default);
    }

    public class CadeauAvisService : ICadeauAvisService
    {
        /// <summary>Le bouton « Lancer un cours » du courriel (demande de Min's).</summary>
        public const string LienCours = "https://mimia.fr/connexion?suite=%2Feleves";

        private readonly SchoolWebAppDatabaseContext _context;
        private readonly IAbonnementRepository _abonnements;
        private readonly IModeleMailRepository _modeles;
        private readonly IEnvoiAutomatiqueRepository _envois;
        private readonly IComposeurModeleMail _composeur;
        private readonly IServiceEmail _email;
        private readonly ILogger<CadeauAvisService> _logger;

        public CadeauAvisService(
            SchoolWebAppDatabaseContext context,
            IAbonnementRepository abonnements,
            IModeleMailRepository modeles,
            IEnvoiAutomatiqueRepository envois,
            IComposeurModeleMail composeur,
            IServiceEmail email,
            ILogger<CadeauAvisService> logger)
        {
            _context = context;
            _abonnements = abonnements;
            _modeles = modeles;
            _envois = envois;
            _composeur = composeur;
            _email = email;
            _logger = logger;
        }

        public async Task<ResultatCadeauAvis> OffrirAsync(int parentId, CancellationToken ct = default)
        {
            if (await _context.CadeauxAvis.AnyAsync(c => c.ParentId == parentId, ct)) return ResultatCadeauAvis.DejaDonne;

            // LE VERROU D'ABORD : la ligne est écrite avant le crédit. Deux dépôts au même instant → l'index unique en
            // refuse un, qui ne crédite rien.
            var cadeau = new CadeauAvis
            {
                ParentId = parentId,
                Statut = CadeauAvis.EnAttente,
                Minutes = CadeauAvis.MinutesOffertes,
                CreeLe = DateTime.UtcNow,
            };
            _context.CadeauxAvis.Add(cadeau);

            try
            {
                await _context.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (EstDoublon(ex))
            {
                _context.Entry(cadeau).State = EntityState.Detached;
                _logger.LogInformation(ex, "Cadeau avis : deja pose pour le parent {Parent} (depot simultane).", parentId);
                return ResultatCadeauAvis.DejaDonne;
            }
            catch (DbUpdateException ex)
            {
                // Correctif Omar (07/12) : SEUL le doublon SQL veut dire « déjà donné ». Toute autre erreur d'écriture ne
                // doit pas perdre le cadeau en silence : sans ligne, Admin › Avis l'affiche « en attente » (voir
                // AvisRepository.GetPourRelectureAsync) et « Créditer l'heure » le reprend.
                _context.Entry(cadeau).State = EntityState.Detached;
                _logger.LogError(ex,
                    "Cadeau avis EN ATTENTE pour le parent {Parent} : ecriture du cadeau en echec, 1 h non ajoutee "
                    + "(a crediter depuis Admin > Avis).", parentId);
                return ResultatCadeauAvis.EnAttente;
            }

            _context.Entry(cadeau).State = EntityState.Detached;
            return await CrediterAsync(cadeau.Id, parentId, ct) ? ResultatCadeauAvis.Credite : ResultatCadeauAvis.EnAttente;
        }

        public async Task<bool> CrediterEnAttenteAsync(int avisId, CancellationToken ct = default)
        {
            var parentId = await _context.AvisClients.Where(a => a.Id == avisId).Select(a => (int?)a.ParentId)
                .FirstOrDefaultAsync(ct);
            if (parentId is null) return false;

            var cadeau = await _context.CadeauxAvis.AsNoTracking()
                .Where(c => c.ParentId == parentId)
                .Select(c => new { c.Id, c.Statut })
                .FirstOrDefaultAsync(ct);

            int cadeauId;
            if (cadeau is null)
            {
                // Cadeau jamais écrit (erreur au dépôt) : on pose la ligne maintenant, puis on la crédite comme les autres.
                var ligne = new CadeauAvis
                {
                    ParentId = parentId.Value,
                    Statut = CadeauAvis.EnAttente,
                    Minutes = CadeauAvis.MinutesOffertes,
                    CreeLe = DateTime.UtcNow,
                };
                _context.CadeauxAvis.Add(ligne);
                try
                {
                    await _context.SaveChangesAsync(ct);
                }
                catch (DbUpdateException ex) when (EstDoublon(ex))
                {
                    // Un autre onglet vient de la poser : c'est lui qui crédite.
                    _context.Entry(ligne).State = EntityState.Detached;
                    return false;
                }
                _context.Entry(ligne).State = EntityState.Detached;
                cadeauId = ligne.Id;
            }
            else if (cadeau.Statut == CadeauAvis.EnAttente) cadeauId = cadeau.Id;
            else return false;

            return await CrediterAsync(cadeauId, parentId.Value, ct);
        }

        /// <summary>
        /// Correctif Omar (07/12) : plus de double crédit (2 onglets admin, double clic, échec de sauvegarde après crédit).
        /// La ligne passe `EnAttente → Credite` par une mise à jour CONDITIONNELLE (exactement 1 ligne touchée) AVANT le
        /// crédit, dans une transaction : si le crédit échoue (pas d'abonnement, exception), tout est annulé et le cadeau
        /// reste « en attente ». Le 2e appel ne touche aucune ligne et ne crédite rien.
        /// </summary>
        private async Task<bool> CrediterAsync(int cadeauId, int parentId, CancellationToken ct)
        {
            EtatQuota? etat;
            var relationnel = _context.Database.IsRelational();
            await using (var transaction = relationnel ? await _context.Database.BeginTransactionAsync(ct) : null)
            {
                if (!await PasserACrediteAsync(cadeauId, relationnel, ct)) return false;

                try
                {
                    etat = await _abonnements.AjusterHeuresAsync(parentId, CadeauAvis.MinutesOffertes, CadeauAvis.Motif, ct);
                }
                catch
                {
                    await AnnulerAsync(transaction, cadeauId, CancellationToken.None);
                    throw;
                }

                if (etat is null)
                {
                    await AnnulerAsync(transaction, cadeauId, CancellationToken.None);
                    _logger.LogWarning(
                        "Cadeau avis EN ATTENTE pour le parent {Parent} : aucun abonnement en cours, 1 h non ajoutee "
                        + "(a crediter depuis Admin > Avis).", parentId);
                    return false;
                }

                if (transaction is not null) await transaction.CommitAsync(ct);
            }

            _logger.LogWarning(
                "Heures ajustees AUTOMATIQUEMENT : {Minutes} min sur le compte {ParentId}. Motif : {Motif}",
                CadeauAvis.MinutesOffertes, parentId, CadeauAvis.Motif);

            await PrevenirAsync(parentId, etat, ct);
            return true;
        }

        /// <summary>`UPDATE CadeauAvis SET statut='Credite' WHERE id=@id AND statut='EnAttente'` : vrai si 1 ligne touchée.</summary>
        private async Task<bool> PasserACrediteAsync(int cadeauId, bool relationnel, CancellationToken ct)
        {
            var maintenant = DateTime.UtcNow;
            if (relationnel)
            {
                return await _context.CadeauxAvis
                    .Where(c => c.Id == cadeauId && c.Statut == CadeauAvis.EnAttente)
                    .ExecuteUpdateAsync(s => s
                        .SetProperty(c => c.Statut, CadeauAvis.Credite)
                        .SetProperty(c => c.CrediteLe, maintenant), ct) == 1;
            }

            // Base en mémoire des tests (ExecuteUpdate non pris en charge) : même règle, écrite tout de suite.
            var ligne = await _context.CadeauxAvis.FirstOrDefaultAsync(c => c.Id == cadeauId && c.Statut == CadeauAvis.EnAttente, ct);
            if (ligne is null) return false;
            ligne.Statut = CadeauAvis.Credite;
            ligne.CrediteLe = maintenant;
            await _context.SaveChangesAsync(ct);
            _context.Entry(ligne).State = EntityState.Detached;
            return true;
        }

        /// <summary>Remet le cadeau « en attente » : rollback en SQL, retour arrière explicite en mémoire.</summary>
        private async Task AnnulerAsync(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? transaction, int cadeauId,
            CancellationToken ct)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(ct);
                _context.ChangeTracker.Clear();
                return;
            }

            var ligne = await _context.CadeauxAvis.FirstOrDefaultAsync(c => c.Id == cadeauId, ct);
            if (ligne is null) return;
            ligne.Statut = CadeauAvis.EnAttente;
            ligne.CrediteLe = null;
            await _context.SaveChangesAsync(ct);
            _context.Entry(ligne).State = EntityState.Detached;
        }

        /// <summary>Violation d'index unique SQL Server (2601) ou de clé (2627) : le cadeau est déjà posé.</summary>
        public static bool EstDoublon(DbUpdateException ex)
        {
            for (Exception? e = ex; e is not null; e = e.InnerException)
                if (e is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 }) return true;
            return false;
        }

        /// <summary>Le courriel « 1 h cadeau ». Toute erreur est avalée : l'heure, elle, reste acquise.</summary>
        private async Task PrevenirAsync(int parentId, EtatQuota etat, CancellationToken ct)
        {
            try
            {
                var modele = await _modeles.GetParCodeAsync(CodeModeleMail.AvisCadeau, ct);
                if (modele is null || string.IsNullOrWhiteSpace(modele.Sujet) || string.IsNullOrWhiteSpace(modele.Texte))
                {
                    _logger.LogWarning("Cadeau avis : modele AVIS_CADEAU absent, aucun courriel au parent {Parent}.", parentId);
                    return;
                }

                if (!modele.Actif)
                {
                    _logger.LogInformation("Cadeau avis : AVIS_CADEAU eteint, aucun courriel au parent {Parent}.", parentId);
                    return;
                }

                var parent = await _context.Parents.AsNoTracking()
                    .Where(p => p.Id == parentId)
                    .Select(p => new { p.Mail, p.Prenom })
                    .FirstOrDefaultAsync(ct);
                if (string.IsNullOrWhiteSpace(parent?.Mail)) return;

                // Au journal avant d'envoyer : une clé déjà prise = déjà parti.
                var reservation = await _envois.ReserverAsync(
                    CodeModeleMail.AvisCadeau, parentId, $"parent:{parentId}", DateTime.UtcNow, ct);
                if (reservation is null) return;

                bool parti;
                try
                {
                    var pieces = await _modeles.GetPiecesAsync(modele.Id, ct);
                    var courriel = _composeur.Composer(modele, pieces, Variables(parent.Prenom, etat.PeriodeFin));

                    await using var session = _email.OuvrirSession();
                    parti = await session.EnvoyerAsync(
                        parent.Mail!, courriel.Sujet, "diffusion", courriel.Valeurs, courriel.Images, courriel.Documents, null, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Courriel « 1 h cadeau » : echec vers le parent {Parent}.", parentId);
                    parti = false;
                }

                if (parti) await _envois.MarquerAsync(reservation.Value, StatutEnvoiAutomatique.Envoye, ct);
                else await _envois.MarquerAsync(reservation.Value, StatutEnvoiAutomatique.Echec, ct);

                _logger.LogInformation(
                    "Courriel « 1 h cadeau » {Resultat} pour le parent {Parent}.", parti ? "envoye" : "en echec", parentId);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Courriel « 1 h cadeau » : erreur pour le parent {Parent} (heure gardee).", parentId);
            }
        }

        /// <summary>`{{prenom}}`, `{{finPeriode}}` (JJ/MM, heure de Paris) et `{{lienCours}}`.</summary>
        public static Dictionary<string, ValeurVariable> Variables(string? prenom, DateTime periodeFinUtc) => new()
        {
            ["prenom"] = new(prenom?.Trim() ?? string.Empty),
            ["finPeriode"] = new(HeureFrance.Locale(periodeFinUtc).ToString("dd/MM")),
            ["lienCours"] = new("Lancer un cours", LienCours),
        };
    }
}
