using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;

namespace SchoolWebApp.Api.Services.Reseaux
{
    /// <summary>
    /// Le corps envoyé par le collecteur du VPS (`outils/reseaux-releve.mjs`) — contrat
    /// `contrat-releves-reseaux.md` (07/12/2026). Noms en snake_case, comme le contrat.
    /// </summary>
    public sealed class CorpsReleves
    {
        [JsonPropertyName("version")] public int Version { get; set; }
        [JsonPropertyName("reseau")] public string? Reseau { get; set; }
        [JsonPropertyName("source")] public string? Source { get; set; }
        [JsonPropertyName("releve_le"), JsonConverter(typeof(DateHeureSouple))] public DateTime? ReleveLe { get; set; }
        [JsonPropertyName("compte")] public CompteEntrant? Compte { get; set; }
        [JsonPropertyName("elements")] public List<ElementEntrant>? Elements { get; set; }
        [JsonPropertyName("releves")] public List<ReleveEntrant>? Releves { get; set; }
        [JsonPropertyName("comptes_jour")] public List<CompteJourEntrant>? ComptesJour { get; set; }
    }

    public sealed class CompteEntrant
    {
        [JsonPropertyName("id_externe")] public string? IdExterne { get; set; }
        [JsonPropertyName("nom")] public string? Nom { get; set; }
    }

    public sealed class ElementEntrant
    {
        [JsonPropertyName("type")] public string? Type { get; set; }
        [JsonPropertyName("id_externe")] public string? IdExterne { get; set; }
        [JsonPropertyName("parent_id_externe")] public string? ParentIdExterne { get; set; }
        [JsonPropertyName("nom")] public string? Nom { get; set; }
        [JsonPropertyName("statut")] public string? Statut { get; set; }
        [JsonPropertyName("lien")] public string? Lien { get; set; }
        [JsonPropertyName("vignette_url")] public string? VignetteUrl { get; set; }
        [JsonPropertyName("publie_le"), JsonConverter(typeof(DateHeureSouple))] public DateTime? PublieLe { get; set; }
        [JsonPropertyName("cumule")] public bool Cumule { get; set; }
    }

    public sealed class ReleveEntrant
    {
        [JsonPropertyName("id_externe")] public string? IdExterne { get; set; }
        [JsonPropertyName("jour")] public DateOnly? Jour { get; set; }
        [JsonPropertyName("depense")] public decimal? Depense { get; set; }
        [JsonPropertyName("impressions")] public long? Impressions { get; set; }
        [JsonPropertyName("portee")] public long? Portee { get; set; }
        [JsonPropertyName("clics")] public long? Clics { get; set; }
        [JsonPropertyName("clics_lien")] public long? ClicsLien { get; set; }
        [JsonPropertyName("vues")] public long? Vues { get; set; }
        [JsonPropertyName("vues_3s")] public long? Vues3s { get; set; }
        [JsonPropertyName("jaime")] public long? Jaime { get; set; }
        [JsonPropertyName("commentaires")] public long? Commentaires { get; set; }
        [JsonPropertyName("enregistrements")] public long? Enregistrements { get; set; }
        [JsonPropertyName("partages")] public long? Partages { get; set; }
        [JsonPropertyName("duree_moyenne_vue_ms")] public int? DureeMoyenneVueMs { get; set; }
        [JsonPropertyName("taux_passage")] public decimal? TauxPassage { get; set; }
        [JsonPropertyName("essais_meta")] public int? EssaisMeta { get; set; }
        [JsonPropertyName("abonnements_meta")] public int? AbonnementsMeta { get; set; }
        [JsonPropertyName("autres")] public JsonElement? Autres { get; set; }
    }

    public sealed class CompteJourEntrant
    {
        [JsonPropertyName("jour")] public DateOnly? Jour { get; set; }
        [JsonPropertyName("abonnes")] public long? Abonnes { get; set; }
        [JsonPropertyName("publications")] public int? Publications { get; set; }
        [JsonPropertyName("portee_compte")] public long? PorteeCompte { get; set; }
    }

    /// <summary>
    /// DATE-HEURE ENTRANTE TOLÉRANTE (contrôle Omar 07/12) : Meta envoie « 2026-12-06T15:40:27+0100 » (décalage SANS
    /// deux-points), que System.Text.Json refuse → 400 sur TOUT le relevé. Ici la valeur est lue comme texte puis convertie par
    /// <see cref="DateTimeOffset.TryParse(string, IFormatProvider, DateTimeStyles, out DateTimeOffset)"/> (culture invariante,
    /// accepte +0100, +01:00, Z) et ramenée en UTC. Illisible, vide ou d'un autre type JSON → null, JAMAIS d'erreur.
    /// </summary>
    public sealed class DateHeureSouple : JsonConverter<DateTime?>
    {
        public override bool HandleNull => true;

        public static DateTime? Lire(string? texte)
        {
            if (string.IsNullOrWhiteSpace(texte)) return null;
            return DateTimeOffset.TryParse(texte.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d)
                ? d.UtcDateTime
                : null;
        }

        public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String) return Lire(reader.GetString());
            reader.Skip();
            return null;
        }

        public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
        {
            if (value is { } v) writer.WriteStringValue(DateTime.SpecifyKind(v, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture));
            else writer.WriteNullValue();
        }
    }

    public sealed record ResultatReleves(int Elements, int Releves, int ComptesJour, int Ignores);

    /// <summary>
    /// L'ÉCRITURE D'UN RELEVÉ — et rien d'autre : ce service ne touche QUE les tables Réseaux (cas figé 3).
    /// Upsert du compte et des éléments par (reseau, id_externe) ; ligne du jour REMPLACÉE par (élément, jour) :
    /// le collecteur renvoie les 7 derniers jours à chaque passage, Meta corrige ses chiffres après coup (cas 5).
    /// Aucun élément n'est jamais effacé (cas 10).
    /// </summary>
    public sealed class ReseauxReleves
    {
        public static readonly string[] ReseauxConnus = ["meta_ads", "instagram", "facebook", "x"];
        public static readonly string[] TypesConnus = ["campagne", "ensemble", "pub", "post", "reel", "carrousel", "story", "tweet"];
        /// <summary>Type pris par un élément envoyé SANS type (contrat : « type par défaut du réseau »).</summary>
        public static string TypeParDefaut(string? reseau) => reseau switch { "instagram" or "facebook" => "post", "x" => "tweet", _ => "pub" };

        /// <summary>Type normalisé : minuscules ; vide → type par défaut du réseau.</summary>
        public static string TypeNormalise(string? type, string? reseau) =>
            string.IsNullOrWhiteSpace(type) ? TypeParDefaut(reseau) : type.Trim().ToLowerInvariant();

        public const int MaxElements = 5000;
        public const int MaxReleves = 50000;

        private readonly SchoolWebAppDatabaseContext _db;

        public ReseauxReleves(SchoolWebAppDatabaseContext db) => _db = db;

        /// <summary>Null si le corps est bon, sinon la raison (→ 400, rien d'écrit).</summary>
        public static string? Verifier(CorpsReleves? corps)
        {
            if (corps is null) return "Corps vide.";
            if (corps.Version != 1) return "Version inconnue (attendu : 1).";
            if (string.IsNullOrWhiteSpace(corps.Reseau) || !ReseauxConnus.Contains(corps.Reseau)) return "Réseau inconnu.";
            if (string.IsNullOrWhiteSpace(corps.Compte?.IdExterne)) return "compte.id_externe manquant.";
            var elements = corps.Elements ?? [];
            var releves = corps.Releves ?? [];
            if (elements.Count > MaxElements || releves.Count > MaxReleves || (corps.ComptesJour?.Count ?? 0) > MaxReleves)
                return "Trop de lignes dans un seul relevé.";
            foreach (var e in elements)
            {
                if (string.IsNullOrWhiteSpace(e.IdExterne)) return "Élément sans id_externe.";
                if (!TypesConnus.Contains(TypeNormalise(e.Type, corps.Reseau))) return $"Type d'élément inconnu : {e.Type}.";
            }
            foreach (var r in releves)
                if (string.IsNullOrWhiteSpace(r.IdExterne) || r.Jour is null) return "Relevé sans id_externe ou sans jour.";
            foreach (var c in corps.ComptesJour ?? [])
                if (c.Jour is null) return "Relevé de compte sans jour.";
            return null;
        }

        public async Task<ResultatReleves> EnregistrerAsync(CorpsReleves corps, DateTime maintenantUtc, CancellationToken ct)
        {
            var reseau = corps.Reseau!;
            // releve_le absent ou illisible → heure de réception (jamais de 400 pour une date)
            var releveLe = corps.ReleveLe is { } rl ? DateTime.SpecifyKind(rl.ToUniversalTime(), DateTimeKind.Utc) : maintenantUtc;
            var elements = corps.Elements ?? [];
            var releves = corps.Releves ?? [];

            // LE COMPTE
            var idCompte = corps.Compte!.IdExterne!.Trim();
            var compte = await _db.ReseauComptes.FirstOrDefaultAsync(c => c.Reseau == reseau && c.IdExterne == idCompte, ct);
            if (compte is null)
            {
                compte = new ReseauCompte { Reseau = reseau, IdExterne = idCompte, Nom = Couper(corps.Compte.Nom, 200) ?? idCompte, Actif = true, CreeLe = maintenantUtc };
                _db.ReseauComptes.Add(compte);
            }
            else if (!string.IsNullOrWhiteSpace(corps.Compte.Nom)) compte.Nom = Couper(corps.Compte.Nom, 200)!;

            // LES ÉLÉMENTS (les parents arrivent avant les enfants ; résolus par navigation : un seul SaveChanges)
            var ids = elements.Select(e => e.IdExterne!.Trim())
                .Concat(releves.Select(r => r.IdExterne!.Trim()))
                .Concat(elements.Where(e => !string.IsNullOrWhiteSpace(e.ParentIdExterne)).Select(e => e.ParentIdExterne!.Trim()))
                .Distinct().ToList();
            var connus = await _db.ReseauElements.Where(e => e.Reseau == reseau && ids.Contains(e.IdExterne)).ToDictionaryAsync(e => e.IdExterne, ct);

            foreach (var e in elements)
            {
                var id = e.IdExterne!.Trim();
                if (!connus.TryGetValue(id, out var el))
                {
                    el = new ReseauElement { Reseau = reseau, IdExterne = id, Compte = compte, CreeLe = maintenantUtc };
                    _db.ReseauElements.Add(el);
                    connus[id] = el;
                }
                el.Type = TypeNormalise(e.Type, reseau);
                el.Nom = Couper(e.Nom, 400) ?? el.Nom;
                el.Statut = Couper(string.IsNullOrWhiteSpace(e.Statut) ? "INCONNU" : e.Statut, 40)!;
                el.Lien = Couper(e.Lien, 1000) ?? el.Lien;
                el.VignetteUrl = Couper(e.VignetteUrl, 2000) ?? el.VignetteUrl;
                el.PublieLe = e.PublieLe is { } p ? DateTime.SpecifyKind(p.ToUniversalTime(), DateTimeKind.Utc) : el.PublieLe;
                el.Cumule = e.Cumule;
                el.MajLe = maintenantUtc;
                if (!string.IsNullOrWhiteSpace(e.ParentIdExterne) && connus.TryGetValue(e.ParentIdExterne.Trim(), out var parent) && parent != el)
                    el.ParentElement = parent;
            }

            // LES RELEVÉS DU JOUR : remplacement de la ligne (élément, jour)
            var elementsExistants = connus.Values.Where(e => e.Id > 0).Select(e => e.Id).ToList();
            var jours = releves.Select(r => r.Jour!.Value).Distinct().ToList();
            var lignes = await _db.ReseauRelevesJour
                .Where(r => elementsExistants.Contains(r.ElementId) && jours.Contains(r.Jour))
                .ToListAsync(ct);
            var parCle = lignes.ToDictionary(r => (r.ElementId, r.Jour));
            var nouvelles = new Dictionary<(ReseauElement, DateOnly), ReseauReleveJour>();

            int ecrits = 0, ignores = 0;
            foreach (var r in releves)
            {
                if (!connus.TryGetValue(r.IdExterne!.Trim(), out var el)) { ignores++; continue; }
                var jour = r.Jour!.Value;
                ReseauReleveJour? ligne = null;
                if (el.Id > 0) parCle.TryGetValue((el.Id, jour), out ligne);
                ligne ??= nouvelles.GetValueOrDefault((el, jour));
                if (ligne is null)
                {
                    ligne = new ReseauReleveJour { Element = el, Jour = jour };
                    _db.ReseauRelevesJour.Add(ligne);
                    nouvelles[(el, jour)] = ligne;
                }
                Remplir(ligne, r, releveLe);
                ecrits++;
            }

            // L'ÉVOLUTION DU COMPTE (lot 2 : Instagram) — même règle de remplacement
            var comptesJour = corps.ComptesJour ?? [];
            if (comptesJour.Count > 0)
            {
                var joursCompte = comptesJour.Select(c => c.Jour!.Value).Distinct().ToList();
                var existants = compte.Id > 0
                    ? await _db.ReseauComptesJour.Where(c => c.CompteId == compte.Id && joursCompte.Contains(c.Jour)).ToDictionaryAsync(c => c.Jour, ct)
                    : new Dictionary<DateOnly, ReseauCompteJour>();
                foreach (var c in comptesJour)
                {
                    if (!existants.TryGetValue(c.Jour!.Value, out var l))
                    {
                        l = new ReseauCompteJour { Compte = compte, Jour = c.Jour.Value };
                        _db.ReseauComptesJour.Add(l);
                        existants[c.Jour.Value] = l;
                    }
                    l.Abonnes = c.Abonnes;
                    l.Publications = c.Publications;
                    l.PorteeCompte = c.PorteeCompte;
                    l.ReleveLe = releveLe;
                }
            }

            await _db.SaveChangesAsync(ct);
            return new ResultatReleves(elements.Count, ecrits, comptesJour.Count, ignores);
        }

        private static void Remplir(ReseauReleveJour l, ReleveEntrant r, DateTime releveLe)
        {
            l.Depense = r.Depense;
            l.Impressions = r.Impressions;
            l.Portee = r.Portee;
            l.Clics = r.Clics;
            l.ClicsLien = r.ClicsLien;
            l.Vues = r.Vues;
            l.Vues3s = r.Vues3s;
            l.Jaime = r.Jaime;
            l.Commentaires = r.Commentaires;
            l.Enregistrements = r.Enregistrements;
            l.Partages = r.Partages;
            l.DureeMoyenneVueMs = r.DureeMoyenneVueMs;
            l.TauxPassage = r.TauxPassage;
            l.EssaisMeta = r.EssaisMeta;
            l.AbonnementsMeta = r.AbonnementsMeta;
            l.Autres = r.Autres is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } a ? a.GetRawText() : null;
            l.ReleveLe = releveLe;
        }

        private static string? Couper(string? s, int max)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.Trim();
            return s.Length <= max ? s : s[..max];
        }

        /// <summary>
        /// CAS FIGÉ 4 : une pub qui n'a rien dépensé un jour a un point à 0 ce jour-là, entre sa 1re et sa dernière
        /// diffusion (le collecteur ne reçoit de Meta que les jours avec des chiffres). Hors de cette plage : rien.
        /// </summary>
        public static List<JourPub> CompleterJours(IEnumerable<JourPub> jours)
        {
            var tries = jours.OrderBy(j => j.Jour).ToList();
            if (tries.Count == 0) return tries;
            var parJour = tries.GroupBy(j => j.Jour).ToDictionary(g => g.Key, g => g.Last());
            var res = new List<JourPub>();
            for (var d = tries[0].Jour; d <= tries[^1].Jour; d = d.AddDays(1))
                res.Add(parJour.TryGetValue(d, out var j) ? j : new JourPub(d, 0m, 0, 0, 0, 0, 0, 0, false));
            return res;
        }
    }

    /// <summary>Un jour d'une pub tel que l'écran le lit. <c>Mesure</c> = faux pour un jour comblé à 0 (cas 4).</summary>
    public sealed record JourPub(DateOnly Jour, decimal Depense, long Impressions, long ClicsLien, long Vues3s, int EssaisMeta, int AbonnementsMeta, long Portee, bool Mesure);
}
