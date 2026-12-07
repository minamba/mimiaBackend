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
            catch (DbUpdateException ex)
            {
                _context.Entry(cadeau).State = EntityState.Detached;
                _logger.LogInformation(ex, "Cadeau avis : deja pose pour le parent {Parent} (depot simultane).", parentId);
                return ResultatCadeauAvis.DejaDonne;
            }

            return await CrediterAsync(cadeau, ct) ? ResultatCadeauAvis.Credite : ResultatCadeauAvis.EnAttente;
        }

        public async Task<bool> CrediterEnAttenteAsync(int avisId, CancellationToken ct = default)
        {
            var parentId = await _context.AvisClients.Where(a => a.Id == avisId).Select(a => (int?)a.ParentId)
                .FirstOrDefaultAsync(ct);
            if (parentId is null) return false;

            var cadeau = await _context.CadeauxAvis
                .FirstOrDefaultAsync(c => c.ParentId == parentId && c.Statut == CadeauAvis.EnAttente, ct);

            return cadeau is not null && await CrediterAsync(cadeau, ct);
        }

        private async Task<bool> CrediterAsync(CadeauAvis cadeau, CancellationToken ct)
        {
            var etat = await _abonnements.AjusterHeuresAsync(
                cadeau.ParentId, CadeauAvis.MinutesOffertes, CadeauAvis.Motif, ct);

            if (etat is null)
            {
                _logger.LogWarning(
                    "Cadeau avis EN ATTENTE pour le parent {Parent} : aucun abonnement en cours, 1 h non ajoutee "
                    + "(a crediter depuis Admin > Avis).", cadeau.ParentId);
                return false;
            }

            cadeau.Statut = CadeauAvis.Credite;
            cadeau.CrediteLe = DateTime.UtcNow;
            await _context.SaveChangesAsync(ct);

            _logger.LogWarning(
                "Heures ajustees AUTOMATIQUEMENT : {Minutes} min sur le compte {ParentId}. Motif : {Motif}",
                CadeauAvis.MinutesOffertes, cadeau.ParentId, CadeauAvis.Motif);

            await PrevenirAsync(cadeau.ParentId, etat, ct);
            return true;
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
