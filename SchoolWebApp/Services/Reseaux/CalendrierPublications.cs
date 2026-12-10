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
        public string? Legende { get; set; }
        public string? LienVisuel { get; set; }
        public string? Responsable { get; set; }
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
        // « youtube » / « short » ajoutés le 08/12/2026 (Shorts de la chaîne YouTube) : colonnes texte (20), sans migration.
        public static readonly string[] Reseaux = ["instagram", "facebook", "x", "tiktok", "youtube"];
        public static readonly string[] Formats = ["post", "reel", "carrousel", "story", "tweet", "video", "short"];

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
            if (s.StartsWith("short")) return "short";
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
            if (EstTiktok(s)) return "tiktok";
            if (EstYoutube(s)) return "youtube";
            return "instagram";
        }

        private static bool EstYoutube(string simplifie) => simplifie == "yt" || simplifie.StartsWith("youtu") || simplifie.StartsWith("you tube");

        // TikTok (09/12/2026, Min's 5964) : « TikTok », « tik tok », « tik-tok », « tt » → « tiktok » (colonne texte, sans migration).
        private static bool EstTiktok(string simplifie) => simplifie == "tt" || simplifie.StartsWith("tik");

        /// <summary>
        /// Écran et collecteur (JSON) : « YouTube », « yt », « Short »… ramenés au code. Une valeur INCONNUE est laissée
        /// telle quelle (elle reste refusée par <see cref="Verifier"/>, jamais rangée d'office dans « instagram »).
        /// </summary>
        public static void Normaliser(EntreePublication e)
        {
            if (e.Reseau is not null)
            {
                var s = Simplifier(e.Reseau);
                if (Reseaux.Contains(s)) e.Reseau = s;
                else if (EstYoutube(s)) e.Reseau = "youtube";
                else if (EstTiktok(s)) e.Reseau = "tiktok";
                else if (s == "fb") e.Reseau = "facebook";
                else if (s == "twitter") e.Reseau = "x";
                else if (s is "ig" or "insta") e.Reseau = "instagram";
            }
            if (e.Format is not null)
            {
                var s = Simplifier(e.Format);
                if (Formats.Contains(s)) e.Format = s;
                else if (s == "shorts") e.Format = "short";
                // X (10/12/2026, Min's 6083) : un post X « image », « photo » ou « texte » est un post (colonne libre, sans migration).
                else if (s is "image" or "photo" or "texte" or "text") e.Format = "post";
            }
        }

        /// <summary>Un lien cliquable à l'écran : http(s) seulement (jamais « javascript: »).</summary>
        public static bool LienValide(string? lien) =>
            string.IsNullOrWhiteSpace(lien)
            || (Uri.TryCreate(lien.Trim(), UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp));

        /// <summary>Contrôle d'une entrée complète (ajout). Renvoie le message d'erreur, ou null.</summary>
        public static string? Verifier(EntreePublication? e, bool ajout)
        {
            if (e is null) return "Corps vide.";
            Normaliser(e);
            if (ajout && string.IsNullOrWhiteSpace(e.Titre)) return "Le titre est obligatoire.";
            if (e.Titre is { Length: > 300 }) return "Titre trop long (300 caractères au plus).";
            if (ajout && e.PrevuLe is null) return "La date prévue est obligatoire.";
            if (e.Statut is not null && !Statuts.Contains(e.Statut)) return "Statut inconnu (idee, prevu, pret, publie, annule).";
            if (e.Reseau is not null && !Reseaux.Contains(e.Reseau)) return "Réseau inconnu.";
            if (e.Format is not null && !Formats.Contains(e.Format)) return "Format inconnu.";
            if (!LienValide(e.Lien)) return "Le lien doit commencer par https://";
            if (e.Code is { Length: > 40 }) return "Code trop long.";
            if (e.Notes is { Length: > 4000 }) return "Notes trop longues.";
            if (e.Legende is { Length: > 4000 }) return "Légende trop longue.";
            if (e.LienVisuel is { Length: > 1000 }) return "Lien du visuel trop long.";
            if (e.Responsable is { Length: > 100 }) return "Responsable trop long.";
            if (e.IdExterne is { Length: > 100 }) return "Identifiant trop long.";
            return null;
        }

        public const string MessagePublieSansLien = "Une publication « Publié » doit avoir son lien (https://…).";

        /// <summary>
        /// Cas figé 16 : « publié » EXIGE un lien. Contrôle de l'état FINAL (statut et lien envoyés, sinon ceux déjà en base).
        /// Renvoie le message d'erreur, ou null.
        /// </summary>
        public static string? VerifierPublie(EntreePublication e, PublicationPrevue? existante)
        {
            var statut = e.Statut ?? existante?.Statut ?? "prevu";
            var lien = e.Lien is not null ? e.Lien : existante?.Lien;
            return statut == "publie" && string.IsNullOrWhiteSpace(lien) ? MessagePublieSansLien : null;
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
            if (e.Legende is not null) p.Legende = string.IsNullOrWhiteSpace(e.Legende) ? null : e.Legende;
            if (e.LienVisuel is not null) p.LienVisuel = string.IsNullOrWhiteSpace(e.LienVisuel) ? null : e.LienVisuel.Trim();
            if (e.Responsable is not null) p.Responsable = string.IsNullOrWhiteSpace(e.Responsable) ? null : e.Responsable.Trim();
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
        /// Lit le CSV (séparateur « ; » ou « , », guillemets acceptés, BOM toléré, 1re ligne = en-têtes) — en-têtes du
        /// vrai calendrier : id, reseau, date, heure, type, contenu, source, repli_fichier, fichier_pret, accroche_1re_image,
        /// objectif, accroche_legende, legende_fichier, condition, statut.
        /// - titre = titre, sinon accroche_legende, sinon accroche_1re_image (sauf « aucune… » / « (… »), sinon objectif,
        ///   sinon « Format id » : une ligne avec une date n'est JAMAIS écartée faute de titre ;
        /// - legende = accroche_legende (ou legende / caption) ; lien_visuel = contenu ; notes = condition + objectif
        ///   (jamais un chemin de fichier : legende_fichier, source, repli_fichier ne sont pas repris) ;
        /// - « remplaçant » (ex. IG-R1) et lignes sans date lisible : ÉCARTÉES (comptées dans <paramref name="ignorees"/>) ;
        /// - « publié » sans lien → importé « prêt » (cas figé 16 : publié exige un lien).
        /// </summary>
        public static List<LigneCsv> LireCsv(string csv, int anneeParDefaut, out int ignorees, List<string> remarques)
        {
            ignorees = 0;
            var resultat = new List<LigneCsv>();
            var lignes = csv.TrimStart('\uFEFF').Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
                .Select((t, i) => (t, n: i + 1)).Where(l => !string.IsNullOrWhiteSpace(l.t)).ToList();
            if (lignes.Count < 2) { remarques.Add("CSV vide."); return resultat; }

            var entete = lignes[0].t.TrimStart('\uFEFF');
            var sep = entete.Count(c => c == ';') >= entete.Count(c => c == ',') ? ';' : ',';
            if (entete.Count(c => c == '\t') > entete.Count(c => c == sep)) sep = '\t';
            var colonnes = Decouper(entete, sep).Select(c => Simplifier(c).Replace(' ', '_')).ToList();

            // Nom exact d'abord ; « debut » accepte aussi un en-tête qui COMMENCE par le nom (jamais pour legende/lien/
            // accroche : « legende_fichier », « lien_visuel » et « accroche_1re_image » sont d'autres colonnes).
            int Col(bool debut, params string[] noms)
            {
                foreach (var n in noms)
                {
                    var i = colonnes.IndexOf(n);
                    if (i >= 0) return i;
                }
                if (debut)
                    foreach (var n in noms)
                    {
                        var i = colonnes.FindIndex(c => c.StartsWith(n));
                        if (i >= 0) return i;
                    }
                return -1;
            }
            int cCode = Col(false, "id", "code", "ref", "reference", "n°", "numero", "num"),
                cDate = Col(true, "date", "jour", "date_prevue", "date_de_publication"),
                cHeure = Col(true, "heure", "horaire"),
                cReseau = Col(true, "reseau", "plateforme", "canal"),
                cFormat = Col(false, "format", "type"),
                cTitre = Col(false, "titre", "sujet", "theme"),
                cAccrocheLegende = Col(false, "accroche_legende"),
                cAccrocheImage = Col(false, "accroche_1re_image", "accroche", "hook"),
                cObjectif = Col(false, "objectif"),
                cCondition = Col(false, "condition"),
                cLegende = Col(false, "legende", "caption"),
                cLienVisuel = Col(false, "lien_visuel", "contenu", "visuel"),
                cResponsable = Col(false, "responsable", "qui"),
                cStatut = Col(true, "statut", "etat"),
                cNotes = Col(false, "notes", "note", "description"),
                cLien = Col(false, "lien", "url", "permalink", "lien_publication");
            if (cDate < 0) { remarques.Add("Colonne « date » introuvable dans l'en-tête."); return resultat; }

            foreach (var (t, n) in lignes.Skip(1))
            {
                var v = Decouper(t, sep);
                string? Val(int i) => i >= 0 && i < v.Count && !string.IsNullOrWhiteSpace(v[i]) ? v[i].Trim() : null;

                var code = Couper(Val(cCode), 40);
                var statutBrut = Val(cStatut);
                if (EstRemplacant(statutBrut)) { ignorees++; remarques.Add($"Ligne {n} ({code ?? "?"}) : remplaçant, non importé."); continue; }

                var date = LireDate(Val(cDate), Val(cHeure), anneeParDefaut);
                if (date is null) { ignorees++; remarques.Add($"Ligne {n} ({code ?? "?"}) : date illisible, ignorée."); continue; }

                var formatBrut = Val(cFormat);
                var format = Format(formatBrut);
                var accrocheImage = Val(cAccrocheImage);
                if (accrocheImage is not null && (Simplifier(accrocheImage).StartsWith("aucune") || accrocheImage.StartsWith('('))) accrocheImage = null;
                var objectif = Val(cObjectif);
                var titre = Val(cTitre) ?? Val(cAccrocheLegende) ?? accrocheImage ?? objectif
                    ?? $"{Majuscule(formatBrut ?? format)} {code}".Trim();

                var notes = string.Join("\n", new[]
                {
                    Val(cNotes),
                    Val(cCondition) is { } cond ? $"Condition : {cond}" : null,
                    objectif is not null ? $"Objectif : {objectif}" : null,
                }.Where(x => x is not null));

                var statut = Statut(statutBrut) ?? "prevu";
                var lien = Val(cLien);
                if (!LienValide(lien)) lien = null;
                if (statut == "publie" && lien is null) { statut = "pret"; remarques.Add($"Ligne {n} ({code ?? "?"}) : « publié » sans lien, importée « prêt »."); }

                resultat.Add(new LigneCsv(n, new EntreePublication
                {
                    Code = code,
                    Reseau = Reseau(Val(cReseau)),
                    Format = format,
                    Titre = Couper(titre, 300),
                    PrevuLe = date,
                    Statut = statut,
                    Legende = Couper(Val(cAccrocheLegende) ?? Val(cLegende), 4000),
                    LienVisuel = Couper(Val(cLienVisuel), 1000),
                    Responsable = Couper(Val(cResponsable), 100),
                    Notes = notes.Length == 0 ? null : Couper(notes, 4000),
                    Lien = lien,
                }));
            }
            return resultat;
        }

        private static string? Couper(string? x, int max) => x is null ? null : x.Length > max ? x[..max] : x;

        private static string Majuscule(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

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
