namespace SchoolWebApp.Dal.Entities
{
    /// <summary>
    /// LA FENÊTRE « VOTRE AVIS SUR MIMIA » MONTRÉE D'ELLE-MÊME AU PARENT — Camara, le 06/12/2026. Une ligne par parent
    /// à qui on l'a déjà montrée : combien de fois, quand pour la dernière, et s'il a demandé qu'on arrête.
    /// </summary>
    public class DemandeAvis
    {
        public int ParentId { get; set; }

        public int Nombre { get; set; }

        public DateTime DerniereLe { get; set; }

        /// <summary>« Ne plus me demander » : plus jamais de fenêtre (le bouton « Mon avis » reste là).</summary>
        public bool NePlusDemander { get; set; }
    }
}
