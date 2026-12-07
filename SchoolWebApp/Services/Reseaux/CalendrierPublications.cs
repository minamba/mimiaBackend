using System.Globalization;
using System.Text;
using SchoolWebApp.Dal.Entities;

namespace SchoolWebApp.Api.Services.Reseaux
{
    /// <summary>Ce qu'on envoie pour ajouter ou modifier une publication prévue (écran admin ou collecteur du VPS).</summary>
    public sealed class EntreePublication
    {
        public string? Code { get; set; }
        public string? Reseau { get; set; }
        public string? Format { get; set; }
        public string? Titre { get; set; }
        /// <summary>« 2026-12-08T18:00 », heure de Paris.</summary>
        public DateTime? PrevuLe { get; set; }
        public string? Statut { get; set; }
        public string? Notes { get; set; }
        public string? Lien { get; set; }
        public string? IdExterne { get; set; }
    }

    /// <summary>Le VPS signale qu'une publication est en ligne.</summary>
    public sealed class EntreePublie
    {
        public int? Id { get; set; }
        public string? Code { get; set; }
        public string? Lien { get; set; }
        public string? IdExterne { get; set; }
        public DateTime? PublieLe { get; set; }
    }

    public sealed class EntreeImport
    {
        public string? Csv { get; set; }
    }

    public sealed record ResultatImport(int Ajoutees, int MisesAJour, int Ignorees, IReadOnlyList<string> Remarques);

    /// <summary>
    /// LE CALENDRIER DES PUBLICATIONS (lot 3, 07/12/2026) : règles pures (statuts, validation, lecture du CSV),
    /// testées sans base. Pas de glisser-déposer : on change la date dans la fiche.
    /// </summary>
    public static class CalendrierPublications
    {
        public static readonly string[] Statuts = ["idee", "prevu", "pret", "publie", "annule"];
        public static readonly string[] Reseaux = ["instagram", "facebook", "x", "tiktok"];
        public static readonly string[] Formats = ["post", "reel", "carrousel", "story", "tweet", "video"];

        public static string Simplifier(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return string.Empty;
            var d = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder();
            foreach (var c in d)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        /// <summary>
        /// Le statut écrit par l'équipe → le code. « remplaçant » (publication de secours, ex. IG-R1) → null : ce n'est
        /// PAS une publication prévue, elle n'entre jamais dans le calendrier. Inconnu → « prevu ».
        /// </summary>
        public static string? Statut(string? brut)
        {
            var s = Simplifier(brut);
            if (s.StartsWith("rempla") || s.StartsWith("secours") || s.StartsWith("reserve")) return null;
            if (s.StartsWith("idee") || s == "brouillon") return "idee";
            if (s.StartsWith("pret") || s == "valide") return "pret";
            if (s.StartsWith("publi") || s == "en ligne" || s == "fait") return "publie";
            if (s.StartsWith("annul") || s == "abandonne") return "annule";
            return "prevu";
        }

        public static bool EstRemplacant(string? statutBrut) => !string.IsNullOrWhiteSpace(statutBrut) && Statut(statutBrut) is null;

        public static string Format(string? brut)
        {
            var s = Simplifier(brut);
            if (s.StartsWith("reel")) return "reel";
            if (s.StartsWith("carrou") || s.StartsWith("carou") || s == "carousel") return "carrousel";
            if (s.StartsWith("stor")) return "story";
            if (s.StartsWith("tweet")) return "tweet";
            if (s.StartsWith("video")) return "video";
            return "post";
        }

        public static string Reseau(string? brut)
        {
            var s = Simplifier(brut);
            if (s.StartsWith("face") || s == "fb") return "facebook";
            if (s == "x" || s.StartsWith("twit")) return "x";
            if (s.StartsWith("tik")) return "tiktok";
            return "instagram";
        }

        /// <summary>Un lien cliquable à l'écran : http(s) seulement (jamais « javascript: »).</summary>
        public static bool LienValide(string? lien) =>
            string.IsNullOrWhiteSpace(lien)
            || (Uri.TryCreate(lien.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp));

        /// <summary>Contrôle d'une entrée complète (ajout). Renvoie le message d'erreur, ou null.</summary>
        public static string? Verifier(EntreePublication? e, bool ajout)
        {
            if (e is null) return "Corps vide.";
            if (ajout && string.IsNullOrWhiteSpace(e.Titre)) return "Le titre est obligatoire.";
            if (e.Titre is { Length: > 300 }) return "Titre trop long (300 caractères au plus).";
            if (ajout && e.PrevuLe is null) return "La date prévue est obligatoire.";
            if (e.Statut is not null && !Statuts.Contains(e.Statut)) return "Statut inconnu (idee, prevu, pret, publie, annule).";
            if (e.Reseau is not null && !Reseaux.Contains(e.Reseau)) return "Réseau inconnu.";
            if (e.Format is not null && !Formats.Contains(e.Format)) return "Format inconnu.";
            if (!LienValide(e.Lien)) return "Le lien doit commencer par https://";
            if (e.Code is { Length: > 40 }) return "Code trop long.";
            if (e.Notes is { Length: > 4000 }) return "Notes trop longues.";
            if (e.IdExterne is { Length: > 100 }) return "Identifiant trop long.";
            return null;
        }

        /// <summary>Applique les champs FOURNIS (null = inchangé). Passer en « publié » sans date → maintenant.</summary>
        public static void Appliquer(PublicationPrevue p, EntreePublication e, DateTime maintenantUtc)
        {
            if (e.Code is not null) p.Code = string.IsNullOrWhiteSpace(e.Code) ? null : e.Code.Trim();
            if (e.Reseau is not null) p.Reseau = e.Reseau;
            if (e.Format is not null) p.Format = e.Format;
            if (e.Titre is not null) p.Titre = e.Titre.Trim();
            if (e.PrevuLe is { } d) p.PrevuLe = DateTime.SpecifyKind(new DateTime(d.Year, d.Month, d.Day, d.Hour, d.Minute, 0), DateTimeKind.Unspecified);
            if (e.Notes is not null) p.Notes = string.IsNullOrWhiteSpace(e.Notes) ? null : e.Notes;
            if (e.Lien is not null) p.Lien = string.IsNullOrWhiteSpace(e.Lien) ? null : e.Lien.Trim();
            if (e.IdExterne is not null) p.IdExterne = string.IsNullOrWhiteSpace(e.IdExterne) ? null : e.IdExterne.Trim();
            if (e.Statut is not null)
            {
                p.Statut = e.Statut;
                if (e.Statut == "publie") p.PublieLe ??= maintenantUtc;
            }
            p.MajLe = maintenantUtc;
        }

        // ------------------------------------------------------------------ lecture du CSV du calendrier existant

        public sealed record LigneCsv(int Numero, EntreePublication Entree);

        /// <summary>
        /// Lit le CSV (séparateur « ; » ou « , », guillemets acceptés, 1re ligne = en-têtes). Les lignes au statut
        /// « remplaçant » sont ÉCARTÉES (comptées dans <paramref name="ignorees"/>), comme les lignes sans date ou sans titre.
        /// </summary>
        public static List<LigneCsv> LireCsv(string csv, int anneeParDefaut, out int ignorees, List<string> remarques)
        {
            ignorees = 0;
            var resultat = new List<LigneCsv>();
            var lignes = csv.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
                .Select((t, i) => (t, n: i + 1)).Where(l => !string.IsNullOrWhiteSpace(l.t)).ToList();
            if (lignes.Count < 2) { remarques.Add("CSV vide."); return resultat; }

            var entete = lignes[0].t.TrimStart('﻿');
            var sep = entete.Count(c => c == ';') >= entete.Count(c => c == ',') ? ';' : ',';
            if (entete.Count(c => c == '\t') > entete.Count(c => c == sep)) sep = '\t';
            var colonnes = Decouper(entete, sep).Select(Simplifier).ToList();

            int Col(params string[] noms)
            {
                foreach (var n in noms)
                {
                    var i = colonnes.FindIndex(c => c == n);
                    if (i >= 0) return i;
                }
                foreach (var n in noms)
                {
                    var i = colonnes.FindIndex(c => c.StartsWith(n));
                    if (i >= 0) return i;
                }
                return -1;
            }
            int cCode = Col("id", "code", "ref", "reference", "n°", "numero", "num"),
                cDate = Col("date", "jour", "date prevue", "date de publication"),
                cHeure = Col("heure", "horaire"),
                cReseau = Col("reseau", "plateforme", "canal"),
                cFormat = Col("format", "type"),
                cTitre = Col("titre", "sujet", "accroche", "hook", "theme", "idee"),
                cStatut = Col("statut", "etat"),
                cNotes = Col("legende", "notes", "note", "caption", "texte", "description"),
                cLien = Col("lien", "url", "permalink");
            if (cDate < 0 || cTitre < 0) { remarques.Add("Colonnes « date » et « titre » introuvables dans l'en-tête."); return resultat; }

            foreach (var (t, n) in lignes.Skip(1))
            {
                var v = Decouper(t, sep);
                string? Val(int i) => i >= 0 && i < v.Count && !string.IsNullOrWhiteSpace(v[i]) ? v[i].Trim() : null;

                var statutBrut = Val(cStatut);
                if (EstRemplacant(statutBrut)) { ignorees++; remarques.Add($"Ligne {n} ({Val(cCode) ?? "?"}) : remplaçant, non importé."); continue; }

                var date = LireDate(Val(cDate), Val(cHeure), anneeParDefaut);
                var titre = Val(cTitre);
                if (date is null || titre is null) { ignorees++; remarques.Add($"Ligne {n} : date ou titre illisible, ignorée."); continue; }

                var lien = Val(cLien);
                resultat.Add(new LigneCsv(n, new EntreePublication
                {
                    Code = Val(cCode) is { } code ? code[..Math.Min(code.Length, 40)] : null,
                    Reseau = Reseau(Val(cReseau)),
                    Format = Format(Val(cFormat)),
                    Titre = titre.Length > 300 ? titre[..300] : titre,
                    PrevuLe = date,
                    Statut = Statut(statutBrut) ?? "prevu",
                    Notes = Val(cNotes) is { } no ? (no.Length > 4000 ? no[..4000] : no) : null,
                    Lien = LienValide(lien) ? lien : null,
                }));
            }
            return resultat;
        }

        public static List<string> Decouper(string ligne, char sep)
        {
            var champs = new List<string>();
            var sb = new StringBuilder();
            var guillemets = false;
            for (var i = 0; i < ligne.Length; i++)
            {
                var c = ligne[i];
                if (guillemets)
                {
                    if (c == '"' && i + 1 < ligne.Length && ligne[i + 1] == '"') { sb.Append('"'); i++; }
                    else if (c == '"') guillemets = false;
                    else sb.Append(c);
                }
                else if (c == '"') guillemets = true;
                else if (c == sep) { champs.Add(sb.ToString()); sb.Clear(); }
                else sb.Append(c);
            }
            champs.Add(sb.ToString());
            return champs;
        }

        /// <summary>« 2026-12-08 », « 08/12/2026 », « 08/12 » (année par défaut), avec ou sans heure (« 18:00 », « 18h30 »). Sans heure → 12:00.</summary>
        public static DateTime? LireDate(string? date, string? heure, int anneeParDefaut)
        {
            if (string.IsNullOrWhiteSpace(date)) return null;
            var d = date.Trim();
            string? h = heure;
            var espace = d.IndexOfAny([' ', 'T']);
            if (espace > 0 && h is null) { h = d[(espace + 1)..]; d = d[..espace]; }
            else if (espace > 0) d = d[..espace];

            DateOnly jour;
            if (DateOnly.TryParseExact(d, ["yyyy-MM-dd", "dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var j)) jour = j;
            else if (DateOnly.TryParseExact($"{d}/{anneeParDefaut}", ["dd/MM/yyyy", "d/M/yyyy"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var j2)) jour = j2;
            else return null;

            int hh = 12, mm = 0;
            if (!string.IsNullOrWhiteSpace(h))
            {
                var parts = h.Trim().ToLowerInvariant().Replace('h', ':').Split(':', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 1 && int.TryParse(parts[0], out var a) && a is >= 0 and < 24) hh = a;
                if (parts.Length >= 2 && int.TryParse(parts[1][..Math.Min(2, parts[1].Length)], out var b) && b is >= 0 and < 60) mm = b;
            }
            return new DateTime(jour.Year, jour.Month, jour.Day, hh, mm, 0, DateTimeKind.Unspecified);
        }
    }
}
