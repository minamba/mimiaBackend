using System.Text.RegularExpressions;

namespace SchoolWebApp.Domain.Models
{
    /// <summary>
    /// LES ANNALES DU BREVET ET DU BAC — Camara, le 29/11/2026 : « une fois qu'un élève est considéré comme prêt,
    /// proposer des exercices type brevet ou bac ». Une fois par an, le serveur trouve la page officielle des sujets
    /// de l'année (education.gouv.fr, lue par l'Internet Archive : le site refuse les robots), télécharge le sujet de
    /// métropole de chaque épreuve, et en tire une FICHE DE STRUCTURE (parties, types d'exercices, barème, verbes de
    /// consigne, gabarits) SANS recopier aucun énoncé. L'administrateur valide chaque fiche ; seule une fiche validée
    /// entre dans la tête du professeur, et seulement en préparation de l'épreuve, quand l'enfant est prêt.
    ///
    /// DROITS (recherche du 29/11/2026) : sujets pris au ministère, jamais chez L'Etudiant ; aucun corrigé repris ; le
    /// professeur écrit ses PROPRES exercices. Le PDF ne sort jamais de l'administration.
    ///
    /// UNE SEULE ANNÉE À LA FOIS : valider la fiche d'une année efface, pour cette épreuve, le PDF et la fiche des
    /// années précédentes (disque et base) — Camara : « pour pas que ça pollue l'espace disque, et supprimés des
    /// cerveaux des professeurs ».
    /// </summary>
    public static class Annales
    {
        /// <summary>Sujet téléchargé, fiche pas encore écrite (ou écriture ratée : voir <c>Erreur</c>).</summary>
        public const string AGenerer = "A_GENERER";

        /// <summary>Fiche écrite par le modèle, en attente de l'administrateur.</summary>
        public const string AValider = "A_VALIDER";

        /// <summary>Fiche validée : c'est elle que reçoit le professeur.</summary>
        public const string Validee = "VALIDEE";

        /// <summary>Écartée par l'administrateur (mauvais sujet, fiche fausse) : jamais donnée au professeur.</summary>
        public const string Rejetee = "REJETEE";

        /// <summary>Au plus quatre PDF par épreuve (le brevet de français en a trois : dictée, compréhension, rédaction).</summary>
        public const int DocumentsMax = 4;

        /// <summary>Plafond d'une fiche : elle part dans le contexte de chaque séance de préparation de l'épreuve.</summary>
        public const int FicheMax = 12_000;

        /// <summary>Un PDF de sujet : 20 Mo au plus (les plus lourds, avec photos, font 3 à 5 Mo).</summary>
        public const int PdfMax = 20 * 1024 * 1024;

        /// <summary>
        /// UNE FICHE COUPÉE (signalement #92, 29/11/2026) : 4 fiches sur 43 s'arrêtaient au milieu d'un mot (« croquis/
        /// schéma/fr », « Contexte : [synthèse d' », « ## 4 ») et passaient « à valider » comme les autres. Rend la
        /// raison en clair, ou null si la fiche paraît complète. Signes retenus : un bloc ``` ouvert, un crochet de
        /// gabarit ouvert sur la dernière ligne, la partie 5 « Gabarit » absente, un titre vide en dernière ligne, une
        /// dernière ligne de texte qui s'arrête sur une lettre sans ponctuation (hors puce de liste).
        /// Une fiche corrigée à la main qui se termine proprement repasse.
        /// </summary>
        public static string? FicheCoupee(string? fiche)
        {
            if (string.IsNullOrWhiteSpace(fiche)) return null;

            var texte = fiche.Replace("\r", string.Empty).TrimEnd();
            var derniere = texte[(texte.LastIndexOf('\n') + 1)..].Trim();

            if (Regex.Matches(texte, "```").Count % 2 == 1) return "un bloc de gabarit n'est pas fermé";
            if (derniere.Count(c => c == '[') > derniere.Count(c => c == ']')) return "elle s'arrête au milieu d'un gabarit";
            if (Regex.IsMatch(derniere, @"^#+\s*\d*[.)]?\s*$")) return "elle s'arrête sur un titre vide";
            if (!Regex.IsMatch(texte, @"gabarit", RegexOptions.IgnoreCase)) return "la partie « Gabarit » manque";
            if (Regex.IsMatch(derniere, @"\p{L}$") && !Regex.IsMatch(derniere, @"^([-*+]\s|\d+[.)]\s)"))
                return "la dernière phrase s'arrête net";

            return null;
        }

        /// <summary>
        /// LA CLÉ D'UNE ÉPREUVE D'UNE ANNÉE SUR L'AUTRE : son code sans l'année. « DNB_2027_MATHS » et
        /// « DNB_2028_MATHS » sont la même épreuve, re-semée pour la session suivante.
        /// </summary>
        public static string CleStable(string code) =>
            Regex.Replace((code ?? string.Empty).Trim().ToUpperInvariant(), @"_20\d\d(?=_|$)", string.Empty);

        /// <summary>
        /// L'ANNÉE DES SUJETS À CHERCHER : celle de juin dernier. Les sujets sortent le jour des épreuves (juin) ; à
        /// partir de juillet, on cherche ceux de l'année ; avant, ceux de l'année d'avant (une API publiée en
        /// novembre trouve donc ceux de juin).
        /// </summary>
        public static int AnneeCible(DateTime maintenant) => maintenant.Month >= 7 ? maintenant.Year : maintenant.Year - 1;

        /// <summary>Après cette date sans page trouvée, l'administrateur est prévenu (une fois) : à lui de coller le lien.</summary>
        public static DateTime AlerteIntrouvableApres(int annee) => new(annee, 7, 15);

        /// <summary>
        /// LE DIPLÔME D'UNE ÉPREUVE, POUR LE FILTRE DE L'ONGLET (29/11/2026, Camara : « filtrer par type de diplôme »).
        /// Lu dans le code de l'examen : son libellé ne suffit pas (« Bac » pour le général ET les quatre séries techno).
        /// </summary>
        public static string Diplome(string examenCode, string examenLibelle)
        {
            var code = (examenCode ?? string.Empty).ToUpperInvariant();
            if (code.StartsWith("DNB")) return "Brevet";
            if (code.StartsWith("BACFR_G")) return "Bac de français et de maths (1re générale)";
            if (code.StartsWith("BACFR_T")) return "Bac de français et de maths (1re technologique)";
            if (code.StartsWith("BAC_GENERAL")) return "Bac général";
            if (code.StartsWith("BAC_PRO")) return "Bac pro";

            var serie = code.StartsWith("BAC_") ? code.Split('_').ElementAtOrDefault(1) : null;
            return serie is { Length: > 0 } ? $"Bac {serie}" : examenLibelle;
        }

        /// <summary>Le titre que porte la page officielle chaque année (2024, 2025, 2026 vérifiés le 29/11/2026).</summary>
        public static string MotifPage(int annee) => $"www.education.gouv.fr/brevet-bac-et-cap-les-sujets-des-examens-{annee}";
    }

    /// <summary>Le sujet d'une épreuve pour une année : ses PDF, sa fiche, son état.</summary>
    public class AnnaleSujet
    {
        public int Id { get; set; }

        /// <summary>L'année du sujet (juin 2026 → 2026). Il sert à préparer l'épreuve de l'année suivante.</summary>
        public int Annee { get; set; }

        /// <summary>Le code de l'épreuve qu'il prépare (<c>EpreuveExamen.Code</c>), sans clé étrangère.</summary>
        public string EpreuveCode { get; set; } = string.Empty;

        /// <summary>Voir <see cref="Annales.CleStable"/>.</summary>
        public string Cle { get; set; } = string.Empty;

        public string Statut { get; set; } = Annales.AGenerer;

        /// <summary>La fiche de structure (Markdown), null tant qu'elle n'est pas écrite.</summary>
        public string? Fiche { get; set; }

        /// <summary>La dernière erreur (téléchargement, lecture, écriture de la fiche), pour l'administrateur.</summary>
        public string? Erreur { get; set; }

        /// <summary>D'où vient le sujet : la page officielle lue, ou « dépôt manuel ».</summary>
        public string? Source { get; set; }

        public DateTime DateCreation { get; set; }

        public DateTime? FicheLe { get; set; }

        public DateTime? ValideLe { get; set; }

        public List<AnnaleDocument> Documents { get; set; } = [];
    }

    /// <summary>Un PDF du sujet, sur le disque (sous-dossier <c>annales/</c> du disque des cours de contrôle).</summary>
    public class AnnaleDocument
    {
        public int Id { get; set; }

        public int SujetId { get; set; }

        public string Nom { get; set; } = string.Empty;

        /// <summary>L'adresse officielle du PDF (null pour un dépôt manuel).</summary>
        public string? Url { get; set; }

        public string Chemin { get; set; } = string.Empty;

        public long Taille { get; set; }
    }

    /// <summary>La recherche d'une année : la page trouvée (ou collée), ce qui a été fait, les alertes envoyées.</summary>
    public class AnnaleCampagne
    {
        public int Annee { get; set; }

        /// <summary>L'adresse officielle de la page des sujets, trouvée ou collée par l'administrateur.</summary>
        public string? PageUrl { get; set; }

        /// <summary>Vrai si l'adresse a été collée à la main (elle n'est alors jamais remplacée par la recherche).</summary>
        public bool LienManuel { get; set; }

        public DateTime? PageTrouveeLe { get; set; }

        /// <summary>Les sujets ont été téléchargés et rattachés : la campagne est faite.</summary>
        public DateTime? TraiteeLe { get; set; }

        public DateTime? DerniereTentativeLe { get; set; }

        public DateTime? AlerteTrouveeLe { get; set; }

        public DateTime? AlerteIntrouvableLe { get; set; }

        public string? Erreur { get; set; }

        public int Sujets { get; set; }
    }

    /// <summary>Une épreuve que les annales peuvent préparer, avec sa définition officielle (BO).</summary>
    public sealed record EpreuvePourAnnale(
        string Code, string Libelle, string ExamenLibelle, int Session, string? Description, string? Remarque,
        string ExamenCode = "")
    {
        /// <summary>Voir <see cref="Annales.Diplome"/>.</summary>
        public string Diplome => Annales.Diplome(ExamenCode, ExamenLibelle);
    }

    /// <summary>La fiche validée qu'un professeur reçoit.</summary>
    public sealed record FicheAnnale(int Id, int Annee, string EpreuveCode, string Fiche);
}
