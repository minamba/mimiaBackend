namespace SchoolWebApp.Dal.Entities
{
    /// <summary>
    /// LE REPÈRE PUBLICITAIRE D'UN PARENT (01/12/2026) — voir <see cref="Domain.Models.ConversionsMeta"/>. Une ligne par
    /// parent, effacée dès l'abonnement signalé, au bout de 90 jours, ou avec le compte (cascade).
    /// </summary>
    public class RepereMetaParent
    {
        public int ParentId { get; set; }

        public string Fbp { get; set; } = string.Empty;

        public string? Fbc { get; set; }

        public string Navigateur { get; set; } = string.Empty;

        public DateTime ReleveLe { get; set; }

        public DateTime? EssaiEnvoyeLe { get; set; }
    }
}
