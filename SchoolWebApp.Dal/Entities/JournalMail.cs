namespace SchoolWebApp.Dal.Entities
{
    /// <summary>
    /// L'HISTORIQUE DES COURRIELS ENVOYÉS — Camara, le 06/12/2026 : « quel mail est parti pour quel parent, à quelle
    /// date ». Une ligne par destinataire et par courriel réellement remis au serveur d'envoi.
    ///
    /// LE CONTENU (pour l'aperçu) est le HTML rendu, compressé, rangé sur le disque des templates (<see cref="Fichier"/>) ;
    /// en base seulement si ce disque n'est pas prêt (<see cref="Contenu"/>), comme les pièces des templates.
    /// </summary>
    public class JournalMail
    {
        public long Id { get; set; }

        public DateTime DateEnvoi { get; set; }

        public string Destinataire { get; set; } = string.Empty;

        /// <summary>Le parent de cette adresse au moment de l'envoi, ou null (une adresse hors parents).</summary>
        public int? ParentId { get; set; }

        public string Sujet { get; set; } = string.Empty;

        /// <summary>Le gabarit du courriel (« diffusion », « bilan », « remboursement »…) : sa nature.</summary>
        public string Gabarit { get; set; } = string.Empty;

        /// <summary>Vrai pour une copie (Cc) ou une copie cachée (Cci).</summary>
        public bool EnCopie { get; set; }

        public string? Fichier { get; set; }

        public byte[]? Contenu { get; set; }
    }
}
