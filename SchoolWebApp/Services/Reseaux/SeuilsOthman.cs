using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services.Reseaux
{
    /// <summary>Ce qu'il faut savoir d'une pub pour la juger : ses chiffres DEPUIS LE LANCEMENT (pas la période de l'écran).</summary>
    public sealed record PubAJuger(
        string? Statut, string? NomCampagne, decimal Depense, long Impressions, long ClicsLien,
        int EssaisMeta, int AbonnementsMeta, decimal Depense24h);

    /// <summary>La pastille d'une pub. <c>Code</c> : vert, jaune, rouge, trop_tot, veille, inactive, hors_seuils.</summary>
    public sealed record Pastille(string Code, string? Jeu, string Raison, string? Tendance);

    /// <summary>
    /// LES SEUILS PAR PUB D'OTHMAN (02/12/2026, `seuils-par-pub-othman.md`) — AFFICHAGE SEULEMENT, simple indicateur aux libellés neutres :
    /// l'écran ne propose JAMAIS de couper ni de mettre en pause une pub (règle de Min's, cas figé 11). Règles appliquées dans l'ordre, la 1re gagne :
    /// 0. moins de 1 € sur les dernières 24 h → « en veille Meta », on ne touche pas ;
    /// seuil minimal 8 € ET 800 impressions → sinon « trop tôt » (avec la tendance, comme dans le tableau d'Othman) ;
    /// jeu A (suivi fiable : coût par essai) ou jeu B (repli : CTR lien et CPC lien).
    /// Tous les seuils se comparent à la dépense Meta BRUTE (HT affichée par Meta), SANS × 1,20 (décision d'Othman, 07/12/2026).
    /// </summary>
    public static class SeuilsOthman
    {
        public const decimal SeuilDepense = 8m;
        public const long SeuilImpressions = 800;
        public const decimal SeuilVeille24h = 1m;

        /// <summary>Les seuils valent pour la campagne « essais » (StartTrial). Une campagne d'interaction n'a pas de pastille.</summary>
        public static bool CampagneHorsSeuils(string? nomCampagne) =>
            nomCampagne is not null && Regex.IsMatch(nomCampagne, "interaction", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>
        /// « Suivi fiable » = Meta voit au moins 1 StartTrial sur la campagne ET au moins 4 essais sur 5 de ceux entrés
        /// en base sur la MÊME fenêtre (<see cref="FenetreSuivi"/> : hier + aujourd'hui jusqu'au relevé, jours de Paris).
        /// Sans essai en base sur cette fenêtre, la 2e condition ne peut pas échouer.
        /// </summary>
        public static bool SuiviFiable(int essaisMetaCampagne, int essaisMeta48h, int essaisBase48h) =>
            essaisMetaCampagne >= 1 && essaisMeta48h * 5 >= essaisBase48h * 4;

        public const string LibelleFenetreSuivi = "hier + aujourd’hui jusqu’au relevé (jours de Paris)";

        /// <summary>
        /// LA FENÊTRE DU JEU A/B, la même pour Meta et pour la base : Meta ne donne que des jours (hier et aujourd'hui,
        /// jours de Paris), aujourd'hui arrêté à l'heure du relevé. La base est donc comptée du début d'hier (Paris) à
        /// l'heure du relevé (UTC), bornes comprises — plus de 48 h glissantes jusqu'à « maintenant ».
        /// </summary>
        public static (DateTime DebutUtc, DateTime FinUtc) FenetreSuivi(DateOnly jourReleve, DateTime releveUtc, TimeZoneInfo paris)
        {
            var debutParis = DateTime.SpecifyKind(jourReleve.AddDays(-1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
            var debut = TimeZoneInfo.ConvertTimeToUtc(debutParis, paris);
            return (DateTime.SpecifyKind(debut, DateTimeKind.Unspecified), DateTime.SpecifyKind(releveUtc, DateTimeKind.Unspecified));
        }

        public static Pastille Juger(PubAJuger p, bool suiviFiable)
        {
            if (CampagneHorsSeuils(p.NomCampagne))
                return new Pastille("hors_seuils", null, "Campagne d’interaction : les seuils d’Othman ne valent que pour la campagne essais.", null);
            if (!string.Equals(p.Statut, "ACTIVE", StringComparison.OrdinalIgnoreCase))
                return new Pastille("inactive", null, "Pub non active : rien à juger.", null);

            var jeu = suiviFiable ? "A" : "B";
            var depense = p.Depense;
            var depense24h = p.Depense24h;

            if (depense24h < SeuilVeille24h)
                return new Pastille("veille", jeu,
                    $"En veille Meta : {Euros(depense24h)} sur les dernières 24 h (moins de 1 €).", null);

            var (code, raison) = suiviFiable ? JeuA(p, depense) : JeuB(p, depense);

            if (depense < SeuilDepense || p.Impressions < SeuilImpressions)
                return new Pastille("trop_tot", jeu,
                    $"Trop tôt : {Euros(depense)} et {p.Impressions} impressions (il faut 8 € ET 800 impressions avant de juger).", code);

            return new Pastille(code, jeu, raison, null);
        }

        private static (string, string) JeuA(PubAJuger p, decimal depense)
        {
            if (p.EssaisMeta == 0)
                return depense >= 12m
                    ? ("rouge", $"Sous les seuils : 0 essai vu par Meta après {Euros(depense)} (seuil 12 €).")
                    : ("jaune", $"À surveiller : aucun essai vu par Meta pour l’instant ({Euros(depense)}).");
            var coutEssai = depense / p.EssaisMeta;
            if (coutEssai > 8m && depense >= 16m)
                return ("rouge", $"Sous les seuils : {Euros(coutEssai)} par essai (> 8 €) après {Euros(depense)}.");
            if (depense >= 60m && (p.AbonnementsMeta == 0 || depense / p.AbonnementsMeta > 40m))
                return ("rouge", $"Sous les seuils : coût pub par abonné > 40 € après {Euros(depense)} ({p.AbonnementsMeta} abonné(s) vu(s) par Meta).");
            if (coutEssai > 8m)
                // > 8 € par essai mais moins de 16 € dépensés : pas encore jugé « sous les seuils » (Omar, 07/12)
                return ("jaune", $"À surveiller : {Euros(coutEssai)} par essai (> 8 €), seuil jugé à partir de 16 € dépensés ({Euros(depense)} pour l’instant).");
            if (coutEssai > 4m)
                return ("jaune", $"À surveiller : {Euros(coutEssai)} par essai (entre 4 et 8 €).");
            return ("vert", $"Dans les seuils : {Euros(coutEssai)} par essai (≤ 4 €).");
        }

        private static (string, string) JeuB(PubAJuger p, decimal depense)
        {
            var ctr = p.Impressions > 0 ? (decimal)p.ClicsLien * 100m / p.Impressions : 0m;
            decimal? cpc = p.ClicsLien > 0 ? depense / p.ClicsLien : null;
            var chiffres = $"CTR lien {ctr.ToString("0.00", Fr)} % · CPC lien {(cpc is { } c ? Euros(c) : "—")}";
            if (ctr < 0.8m || cpc is null || cpc > 1.00m) return ("rouge", $"Sous les seuils (repli CTR/CPC) : {chiffres} (seuils < 0,8 % ou > 1,00 €).");
            if (ctr >= 1.2m && cpc <= 0.70m) return ("vert", $"Dans les seuils (repli CTR/CPC) : {chiffres}.");
            return ("jaune", $"À surveiller (repli CTR/CPC) : {chiffres}.");
        }

        private static readonly System.Globalization.CultureInfo Fr = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");

        private static string Euros(decimal v) => v.ToString("0.00", Fr) + " €";

        /// <summary>
        /// La dépense des DERNIÈRES 24 H estimée à partir des jours (Meta donne des jours, pas des heures) : tout le jour
        /// du relevé + la part de la veille qui tombe dans les 24 h (ex. relevé à 07h : 17/24 de la veille).
        /// </summary>
        public static decimal Depense24h(IReadOnlyDictionary<DateOnly, decimal> depenseParJour, DateOnly jourReleve, double heureReleve)
        {
            var part = (decimal)Math.Clamp((24d - heureReleve) / 24d, 0d, 1d);
            return depenseParJour.GetValueOrDefault(jourReleve) + depenseParJour.GetValueOrDefault(jourReleve.AddDays(-1)) * part;
        }
    }
}
