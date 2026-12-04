using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LE GARDE-FOU DE LA FIGURE — Camara, le 11/11/2026 : « mets le garde-fou directement pour éviter que le professeur
    /// ne respecte pas bien la syntaxe ».
    ///
    /// Le professeur de maths trace ses figures par un bloc [FIGURE] (une instruction par ligne), que l'ÉCRAN lit et
    /// dessine — voir <c>figureGeo.js</c>. Deux filets ici, sans second lecteur côté serveur (deux lecteurs finiraient
    /// par ne plus dire la même chose) :
    ///
    /// 1. CE QUE L'ÉCRAN N'A PAS SU DESSINER revient au professeur au tour suivant, comme un fait : l'écran le relève
    ///    dans son dernier message et l'envoie avec celui de l'élève. On ne garde QUE des lignes qui figurent mot pour
    ///    mot dans un bloc [FIGURE] de ce message : le champ vient du navigateur, il ne doit pas pouvoir souffler autre
    ///    chose au professeur.
    ///
    /// 2. LA SYNTAXE, RAPPELÉE À CHAQUE TOUR DE GÉOMÉTRIE en maths : une règle lue une fois en haut du prompt ne tient
    ///    pas (voir « une règle de prompt ne vaut pas un fait »).
    /// </summary>
    public static partial class LecteurFigure
    {
        private const int LignesMax = 8;
        private const int LongueurMax = 160;

        /// <summary>Les lignes signalées par l'écran qui sont VRAIMENT dans un [FIGURE] du dernier message du professeur.</summary>
        public static IReadOnlyList<string> Verifiees(IEnumerable<string>? signalees, string? dernierMessageProf)
        {
            if (signalees is null || string.IsNullOrEmpty(dernierMessageProf)) return Array.Empty<string>();

            var blocs = Blocs().Matches(dernierMessageProf).Select(m => m.Groups[1].Value).ToList();
            if (blocs.Count == 0) return Array.Empty<string>();

            return signalees
                .Select(l => l?.Trim() ?? string.Empty)
                .Where(l => l.Length is > 0 and <= LongueurMax)
                .Where(l => blocs.Any(b => b.Contains(l, StringComparison.Ordinal)))
                .Distinct()
                .Take(LignesMax)
                .ToList();
        }

        [GeneratedRegex(@"\[FIGURE\]([\s\S]*?)(?:\[/FIGURE\]|$)")]
        private static partial Regex Blocs();

        /// <summary>Ce cours est-il de maths ?</summary>
        public static bool EnMaths(string? agentSlug) =>
            agentSlug is not null && agentSlug.Contains("math", StringComparison.OrdinalIgnoreCase);

        [GeneratedRegex(
            @"perpendicul|parall[eè]l|\bdroites?\b|demi-droite|\bsegments?\b|triangle|\bcercles?\b|\bfigure|construi|\btrac|sym[ée]tri|\bmilieu|angle droit|[ée]querre|\bcompas\b|quadrilat|rectangle|\bcarr[ée]s?\b|losange|parall[ée]logramme|m[ée]diatrice|bissectrice|thal[eè]s|pythagore",
            RegexOptions.IgnoreCase)]
        private static partial Regex MotsDeGeometrie();

        /// <summary>
        /// Un tour de géométrie : l'élève en parle, ou le dernier message du professeur portait une figure.
        /// </summary>
        public static bool ParleDeGeometrie(string? messageEleve, string? dernierMessageProf) =>
            (dernierMessageProf?.Contains("[FIGURE]", StringComparison.Ordinal) ?? false)
            || (!string.IsNullOrWhiteSpace(messageEleve) && MotsDeGeometrie().IsMatch(messageEleve));

        /// <summary>La syntaxe, en une ligne : ce que l'écran sait tracer.</summary>
        public const string Syntaxe =
            "point A | point A (2 ; 3) | point E sur (d) | segment [AB] | segment [AB] de 5 cm | droite (AB) | droite (AB) : (d) | "
            + "demi-droite [AB) | perpendiculaire à (AB) passant par C : (d) | parallèle à (AB) passant par C : (d') | "
            + "intersection de (d) et (AB) : H | milieu de [AB] : I | cercle de centre O de rayon 3 cm | cercle de centre O passant par A | "
            + "symétrique de M par rapport à (d) : M' | symétrique de M par rapport à O : N | triangle ABC [rectangle en A | isocèle en A | équilatéral] | "
            + "triangle ABC de côtés AB = 5, BC = 4, AC = 3 | rectangle ABCD de longueur 5 et de largeur 3 | carré ABCD de côté 4 | polygone ABCDE";

        /// <summary>
        /// La syntaxe COMPLÈTE, fractions comprises : seulement dans les faits rares (figure incomprise). Le rappel de
        /// CHAQUE tour de géométrie garde la syntaxe d'avant (<see cref="Syntaxe"/>) : il est hors cache, 30 jetons de plus
        /// à chaque tour coûtaient pour rien — les fractions sont déjà dans le prompt de maths (en cache) et dans le fait
        /// du dessin absent (CORRIGER d'Ismail #79, point 5).
        /// </summary>
        public const string SyntaxeComplete = Syntaxe + " | " + SyntaxeFractions;

        /// <summary>
        /// Les fractions que l'écran sait tracer (signalement #79) : un disque (pizza, gâteau) ou un rectangle (tablette,
        /// bande) partagé en 2 à 12 parts égales, quelques parts coloriées — voir <c>figureGeo.js</c>, « les fractions ».
        /// </summary>
        public const string SyntaxeFractions =
            "disque partagé en 4 parts égales, 1 coloriée | rectangle partagé en 3 parts égales, 2 coloriées";

        /// <summary>Le rappel d'un tour de géométrie.</summary>
        public const string Rappel =
            "[FIGURE DE GÉOMÉTRIE : si tu montres une figure, c'est dans [ARDOISE][FIGURE] … [/FIGURE][/ARDOISE], UNE instruction par ligne, "
            + "SEULEMENT sous ces formes : " + Syntaxe + ". Jamais de figure en caractères (/, \\, -), jamais de texte libre dans le bloc. "
            + "Si l'exercice demande à l'élève de CONSTRUIRE, c'est lui qui construit sur son cahier, puis tu demandes la photo.]";

        /// <summary>Le fait du tour quand l'écran n'a pas tout dessiné.</summary>
        public static string Fait(IReadOnlyList<string> lignes) =>
            "[TA FIGURE N'EST PAS ENTIÈREMENT DESSINÉE : l'écran n'a pas compris "
            + (lignes.Count == 1 ? "cette ligne" : "ces lignes")
            + " de ton dernier bloc [FIGURE] — "
            + string.Join(" ; ", lignes.Select(l => $"« {l} »"))
            + ". L'élève voit donc une figure incomplète. Dans ta réponse, récris TOUT le bloc [ARDOISE][FIGURE] … [/FIGURE][/ARDOISE] "
            + "avec uniquement ces formes : " + SyntaxeComplete + ". Ce qui ne s'exprime pas ainsi, dis-le en mots dans ta bulle. "
            + "N'en parle pas à l'élève : corrige, c'est tout.]";

        // ------------------------------------------------------------------ le dessin annoncé, absent du tableau

        /// <summary>Combien de messages du professeur on remonte pour savoir ce que montre le tableau.</summary>
        public const int MessagesSuivis = 16;

        [GeneratedRegex(@"\[ARDOISE\]([\s\S]*?)(?:\[/ARDOISE\]|$)", RegexOptions.IgnoreCase)]
        private static partial Regex Ardoises();

        /// <summary>
        /// Le professeur MONTRE à l'élève un dessin qui serait sous ses yeux : « regarde cette pizza », « regarde bien le
        /// dessin de la pizza », « observe ces parts », « voici le cercle », « le dessin au tableau ». Texte normalisé :
        /// minuscules, sans accents, apostrophes droites.
        ///
        /// PAS UN RENVOI (on se tait) : « fais un dessin », « ton dessin » / « ta figure » (ceux de l'élève, sur sa photo :
        /// « figure » n'est donc jamais lu, c'est trop souvent la sienne) ; ce qui est à lui ou à son énoncé (« le schéma de
        /// ton exercice », « ce triangle sur ton cahier ») ; les maths qui n'ont rien d'un dessin (« l'image de 3 par f »,
        /// « l'image par la fonction », « le carré de 5 »). « Parts », « morceaux » et « formes » ne comptent qu'avec un
        /// démonstratif (« ces parts ») : « voici la part de chacun » (division) et « la bonne forme » ne montrent rien.
        ///
        /// CORRIGER d'Ismail (04/12/2026) — formes ajoutées : « Regarde, Adam, cette pizza », « Regarde : la pizza est
        /// coupée », « Sur le dessin, on voit », « Regarde sur le dessin : », « Regarde les parts coloriées », « les parts
        /// sur la pizza du tableau », « la pizza dessinée ». Plus lues : la bande NUMÉRIQUE (une suite de nombres, pas un
        /// dessin), « le schéma de la phrase », ce qui est chez l'élève (« la tablette de chocolat que tu as chez toi »).
        ///
        /// CORRIGER n°2 d'Ismail (04/12/2026) : « sur / dans le gâteau, la pizza, la tarte » n'est plus un renvoi (« 12 bougies
        /// sur le gâteau », « dans ce gâteau, il y a 3 œufs ») ; seuls « sur / dans le dessin, le schéma, l'illustration,
        /// l'image » le restent. Et « sur / dans ton, ta, tes » plus loin dans la phrase désigne ce qui est à l'élève
        /// (« les parts coloriées en bleu sur ton cahier »).
        /// </summary>
        [GeneratedRegex(
            @"(?<!\p{L})(?:regarde|regardez|observe|observez|vois|voici|voila)(?:\s*,\s*\p{L}+\s*,)?(?:\s+(?:bien|attentivement|encore|donc))?(?:\s*:\s*|\s+)"
            + @"(?:(?:ce|cet|cette|ces|la|le|les|l'|mon|ma|mes)\s*(?:(?:belle|beau|grosse|gros|petite|petit|grande|grand)\s+)?"
            + @"(?:pizzas?|gateaux?|tartes?|galettes?|crepes?|tablettes?|bandes?|disques?|ronds?|cercles?|carres?|rectangles?|triangles?"
            + @"|dessins?|schemas?|illustrations?|images?)"
            + @"|(?:ce|cet|cette|ces)\s+(?:(?:belle|beau|grosse|gros|petite|petit|grande|grand)\s+)?(?:formes?|parts?|morceaux?))(?!\p{L})"
            + Exclusions
            + @"|(?<!\p{L})(?:sur|dans)\s+(?:le|ce|mon|la|cette|ma)\s+(?:dessins?|schemas?|illustrations?|images?)(?!\p{L})"
            + Exclusions
            + @"|(?<!\p{L})(?:la|les|ces|cette)\s+parts?\s+(?:coloriee|colorie|coloree|grisee|hachuree)s?(?!\p{L})"
            + Exclusions
            + @"|(?<!\p{L})(?:pizzas?|gateaux?|tartes?|galettes?|tablettes?|disques?|cercles?|dessins?|schemas?|illustrations?|images?)"
            + @"\s+(?:(?:dessinee?s?|tracee?s?)(?!\p{L})(?:\s+(?:au|du|sur le)\s+tableau)?|(?:au|du|sur le)\s+tableau)(?!\p{L})")]
        private static partial Regex RenvoiAUnDessin();

        /// <summary>
        /// Ce qui suit le mot et dit que ce n'est pas un dessin du tableau : le sien (ton, ta, tes ; sur ton cahier), son
        /// énoncé, une fonction (« l'image de 3 par f »), une bande NUMÉRIQUE, le schéma d'une PHRASE, une chose de chez lui.
        /// </summary>
        private const string Exclusions =
            @"(?!\s+(?:(?:de|du|des|par)\s+|d')(?:-?\d|[a-z](?!\p{L})|(?:ton|ta|tes)(?!\p{L})|l'enonce|l'exercice|la photo|la fonction|la phrase|phrases?(?!\p{L})))"
            + @"(?!\s+par(?!\p{L}))(?!\s+(?:sur|dans|de|du)\s+(?:ton|ta|tes)(?!\p{L}))"
            + @"(?!\s+numeriques?(?!\p{L}))"
            + @"(?![^.!?\n]*(?:chez (?:toi|vous)|a la maison|dans ta cuisine))"
            + @"(?![^.!?\n]*(?<!\p{L})(?:sur|dans)\s+(?:ton|ta|tes)(?!\p{L}))";

        /// <summary>
        /// En français et en anglais, l'écran montre de vraies images HORS du tableau (ImageAuTableau, LectureDImage :
        /// la pizza 🍕 de la banque des sons, le gâteau des mots illustrés, « pizza, cake, circle, square, triangle » en
        /// anglais), posées par des messages techniques que l'historique filtré ne montre pas. On ne peut pas savoir ici
        /// si « regarde ce gâteau » renvoie à l'une d'elles : dans ces deux matières, PAS DE FAIT DU TOUT (CORRIGER
        /// d'Ismail #79, point 1 — une contradiction d'une vraie image est pire qu'un renvoi manqué).
        /// </summary>
        public static bool ImagesALEcran(string? matiereCode) =>
            string.Equals(matiereCode, "FRANCAIS", StringComparison.OrdinalIgnoreCase)
            || string.Equals(matiereCode, "ANGLAIS", StringComparison.OrdinalIgnoreCase);

        private static string Normaliser(string texte)
        {
            var decompose = texte.Replace('’', '\'').Replace('‘', '\'').ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD);
            return new string(decompose.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
        }

        /// <summary>
        /// La règle d'une droite graduée au tableau (« |----|----| »), que le code redessine (signalement #77, voir
        /// <see cref="DroiteGraduee"/>, même motif) : c'est un dessin, « regarde bien le dessin » y renvoie à bon droit.
        /// </summary>
        [GeneratedRegex(@"^[ ]*[|+├┼┤](?:[-─_]+[|+├┼┤])+[ ]*\r?$", RegexOptions.Multiline)]
        private static partial Regex RegleDeDroiteGraduee();

        /// <summary>
        /// Le tableau porte-t-il un dessin ? Même lecture que l'écran : le dernier message du professeur qui a une ardoise
        /// donne le tableau, un effacement avant lui veut dire vide. Un dessin = un bloc [FIGURE], un SVG ou une figure de la
        /// bibliothèque (SCHEMA:) ; dans le doute (plusieurs ardoises), une seule qui dessine suffit.
        /// </summary>
        public static bool DessinAuTableau(IReadOnlyList<string?> messagesDuProf)
        {
            for (var i = messagesDuProf.Count - 1; i >= 0; i--)
            {
                var texte = messagesDuProf[i] ?? string.Empty;
                var ardoises = Ardoises().Matches(texte);
                if (ardoises.Count > 0)
                {
                    return ardoises.Any(a =>
                    {
                        var corps = a.Groups[1].Value;
                        return corps.Contains("[FIGURE]", StringComparison.OrdinalIgnoreCase)
                            || corps.Contains("<svg", StringComparison.OrdinalIgnoreCase)
                            || corps.TrimStart().StartsWith("SCHEMA:", StringComparison.OrdinalIgnoreCase)
                            || RegleDeDroiteGraduee().IsMatch(corps);
                    });
                }
                if (texte.Contains("[TABLEAU_EFFACE]", StringComparison.Ordinal)) return false;
            }
            return false;
        }

        /// <summary>
        /// LE DESSIN ANNONCÉ, ABSENT DU TABLEAU — Mins, le 25/11/2026, signalement #79 (Adam, CE1 / Maths / Fractions). Nora
        /// dit « Regarde cette pizza : » au-dessus d'un tableau qui ne porte que la phrase « Pizza coupée en 2 parts égales »,
        /// puis « Regarde bien le dessin de la pizza » ; l'élève répond « je vois pas de dessin ». Même défaut que #48 (les
        /// formes du CP, réglé pour les seules formes par <see cref="FormesAuTableau"/>) : le modèle croit avoir montré ce
        /// qu'il a seulement décrit.
        ///
        /// Le code sait ce que montre le tableau : si le dernier message du professeur (hors tableau) renvoie l'élève à un
        /// dessin et que le tableau n'en porte aucun, le fait du tour le lui dit, avec de quoi le tracer. Null sinon.
        /// </summary>
        public static string? FaitDessinAbsent(IReadOnlyList<string?> messagesDuProf, bool enMaths = true, bool imagesALEcran = false)
        {
            if (imagesALEcran || messagesDuProf.Count == 0) return null;
            var dernier = messagesDuProf[^1];
            if (string.IsNullOrWhiteSpace(dernier)) return null;

            var horsTableau = Normaliser(Ardoises().Replace(dernier, " "));
            var renvoi = RenvoiAUnDessin().Match(horsTableau);
            if (!renvoi.Success || DessinAuTableau(messagesDuProf)) return null;

            var commentLeMontrer = enMaths
                ? "trace-le dans CE message : [ARDOISE] [FIGURE] … [/FIGURE] [/ARDOISE], une instruction par ligne — une fraction : "
                    + "« disque partagé en 2 parts égales, 1 coloriée » (pizza, gâteau) ou « rectangle partagé en 4 parts égales, "
                    + "1 coloriée » (tablette, bande), de 2 à 12 parts ; une figure de géométrie : les formes habituelles du bloc [FIGURE]"
                : "remets dans CE message une planche de ta liste « LES PLANCHES QUE TU PEUX AFFICHER » par sa clé "
                    + "([ARDOISE] SCHEMA:la-cle [/ARDOISE]), seulement si elle y figure et convient — jamais une clé absente de cette liste";

            return "[Fait pour ce tour, vérifié par l'application, qui l'emporte sur tes souvenirs — LE TABLEAU NE MONTRE AUCUN "
                + $"DESSIN. Ton dernier message renvoyait l'élève à un dessin (« {renvoi.Value} »), mais le tableau n'affiche que du "
                + "texte : l'élève ne voit aucun dessin. Une phrase qui décrit un dessin n'est pas un dessin. Ne lui parle d'aucun "
                + "dessin, d'aucune image ni d'aucune pizza « à regarder » tant que tu ne l'as pas tracé. Pour le montrer, "
                + commentLeMontrer + ". Sinon, dis-le en mots, sans « regarde ». Pas d'excuses longues : une demi-phrase suffit s'il te l'a fait remarquer.]";
        }
    }
}
