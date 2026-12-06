namespace SchoolWebApp.Domain.Services
{
    /// <summary>
    /// L'ESSAI NÉ AVEC LA FICHE PRÉVIENT META (06/12/2026, StartTrial perdu du parent 73). À la première connexion, le
    /// repère publicitaire et la fiche du parent (qui ouvre l'essai) arrivent par deux requêtes PARALLÈLES. Le repère ne
    /// prévient Meta que si l'essai existe déjà ; arrivé 4 ms avant lui, il ne voyait rien, et la création de l'essai
    /// n'envoyait jamais rien. Désormais chacun écrit d'abord puis regarde l'autre : le second arrivé envoie.
    /// Implémenté dans l'API (conversions Meta) : n'envoie que si un repère existe, une seule fois par parent.
    /// </summary>
    public interface ISignalEssaiOuvert
    {
        Task EssaiOuvertAsync(int parentId, CancellationToken ct = default);
    }
}
