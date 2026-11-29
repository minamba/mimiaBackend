namespace SchoolWebApp.Domain.Services
{
    /// <summary>
    /// LES PDF DES ANNALES SUR LE DISQUE (29/11/2026) : sous-dossier <c>annales/</c> du disque des cours de contrôle,
    /// créé par l'API elle-même (Camara : « que le dossier se crée bien tout seul »). Même marque que ce disque : sans
    /// elle, rien n'est écrit (un dossier hors du montage disparaîtrait au prochain <c>docker compose up</c>).
    /// </summary>
    public interface IStockageAnnales
    {
        /// <summary>Vrai si le disque est monté (marque <c>STOCKAGE-MIMIA</c> présente).</summary>
        bool Pret { get; }

        /// <summary>Crée le dossier s'il manque. Rend faux si le disque n'est pas prêt.</summary>
        bool Preparer();

        /// <summary>Écrit un PDF d'une année ; rend son chemin relatif.</summary>
        Task<string> EcrireAsync(int annee, byte[] donnees, string nom, CancellationToken ct = default);

        Task<byte[]?> LireAsync(string cheminRelatif, CancellationToken ct = default);

        void Supprimer(string? cheminRelatif);
    }
}
