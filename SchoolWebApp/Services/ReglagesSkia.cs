namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// Les usages de Skia côté serveur qu'on allume un par un (10/12/2026).
    ///
    /// POURQUOI. Jusqu'au 10/12, le natif Skia ne se chargeait pas en prod
    /// (libfontconfig.so.1 absente de l'image Debian 12). Le correctif le
    /// répare pour les examens blancs (ReducteurImages, toujours actif). Il
    /// réveillerait aussi, d'un coup, trois usages des séances qui n'ont
    /// jamais tourné en prod : la planche marquée, le rendu des planches SVG
    /// et les images des Word/PowerPoint. Leur effet sur le cours et sur le
    /// coût d'une séance n'est pas encore mesuré : ils restent ÉTEINTS tant que
    /// Min's ne les allume pas.
    ///
    /// ÉTEINT = la fonction rend exactement ce qu'elle rendait en prod avant le
    /// correctif (planche d'origine, null, aucune image), sans appeler Skia.
    ///
    /// Réglages : <c>Skia:PlanchesSeances</c> (MarqueurPlanche, RasteriseurSvg)
    /// et <c>Skia:ImagesOffice</c> (ExtracteurTexteOffice hors examens blancs).
    /// Absents = false. Lus une fois au démarrage (Program.cs).
    /// </summary>
    public static class ReglagesSkia
    {
        public static bool PlanchesSeances { get; private set; }

        public static bool ImagesOffice { get; private set; }

        public static void Charger(IConfiguration configuration)
        {
            PlanchesSeances = configuration.GetValue("Skia:PlanchesSeances", false);
            ImagesOffice = configuration.GetValue("Skia:ImagesOffice", false);
        }
    }
}
