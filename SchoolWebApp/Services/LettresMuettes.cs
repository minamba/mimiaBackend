using System.Text;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// UNE LETTRE MUETTE NE S'ENTEND PAS, ET LE PROFESSEUR NE DOIT JAMAIS DIRE LE CONTRAIRE — signalement #58 d'Adam,
    /// le 21/11/2026, dictée de mots au CP : « chat » dicté, « cha » écrit, et la correction « il manque une petite
    /// lettre à la fin de « chat ». Tu l'entends, ce son à la fin, « cha-t » ? ». On apprenait à un enfant de six ans
    /// à entendre un [t] qui n'existe pas : une fausse règle d'encodage, sur une notion de base.
    ///
    /// LE CODE TRANCHE, PAS LE MODÈLE (même leçon que les verdicts de calcul et les indices des nombres) : laissé
    /// libre, il explique une lettre oubliée par l'oreille, parce que c'est l'explication de toutes les autres lettres
    /// oubliées. Ici l'application compare chaque mot dicté à ce que l'enfant a écrit, et quand la seule différence
    /// est une fin MUETTE — oubliée, en trop ou remplacée —, le professeur reçoit le fait au tour même, avec la façon
    /// juste d'en parler : elle ne s'entend pas ; on la retient, ou un mot de la même famille la fait entendre.
    ///
    /// PRUDENT PAR CONSTRUCTION : un mot n'est retenu que si la différence est UNIQUEMENT une fin muette. Le moindre
    /// doute (consonne finale qui se prononce — « bus », « sept », « ours » —, « e » qui fait sonner la consonne
    /// d'avant — « petit » pour « petite ») et le mot sort de la liste : pas de fait vaut mieux qu'un fait faux.
    ///
    /// Français seulement : c'est l'orthographe du français qui a ces lettres-là.
    /// </summary>
    public static class LettresMuettes
    {
        public enum Sorte
        {
            /// <summary>« cha » pour « chat » : la fin muette est oubliée.</summary>
            Oubliee,

            /// <summary>« chats » pour « chat » (un seul) : une lettre muette en trop.</summary>
            EnTrop,

            /// <summary>« chas » pour « chat » : une fin muette, mais pas la bonne.</summary>
            Remplacee,
        }

        /// <param name="Dicte">Le mot dicté, tel que la comparaison le lit (minuscules, sans ponctuation).</param>
        /// <param name="Copie">Ce qu'il a écrit à sa place.</param>
        /// <param name="Lettres">Les lettres muettes en cause : oubliées, en trop, ou celles du mot dicté (remplacées).</param>
        /// <param name="Ecrites">Pour <see cref="Sorte.Remplacee"/> : la fin muette qu'il a écrite à la place.</param>
        public sealed record Ecart(string Dicte, string Copie, Sorte Sorte, string Lettres, string Ecrites);

        private const string ConsonnesMuettes = "tdsxzpg";
        private const string Voyelles = "aeiouyàâäéèêëîïôöùûüœ";

        /// <summary>Les mots dont la consonne finale SE PRONONCE : jamais muette, jamais dans le fait.</summary>
        private static readonly HashSet<string> FinPrononcee = new(StringComparer.Ordinal)
        {
            // s
            "bus", "autobus", "ours", "os", "fils", "mars", "tennis", "cactus", "hélas", "maïs", "jadis", "vis", "sens",
            "bis", "iris", "lotus", "virus", "atlas", "as", "terminus", "rébus", "prospectus", "humus", "blocus", "campus",
            "bonus", "sinus", "oasis", "express", "plus", "tous", "lis", "albatros", "rhinocéros", "ananas", "biceps",
            "chips", "jeans", "papyrus", "hibiscus", "eucalyptus", "pancréas", "myosotis", "tournevis", "métis", "gratis",
            "ibis", "kermès", "palmarès", "cosinus", "minus", "chorus", "pénis", "en-tête",
            // s qui se prononce, retour d'Omar sur #58 (« cassis » et les mots du même type)
            "cassis", "mœurs", "moeurs", "aloès", "florès", "ès", "pastis", "volubilis", "lapis", "pubis", "abribus",
            "minibus", "omnibus", "airbus", "trolleybus", "bibus", "calvados", "pathos", "cosmos", "tétanos", "thermos",
            "albinos", "vasistas", "fœtus", "foetus", "cubitus", "humérus", "utérus", "processus", "consensus",
            "détritus", "rictus", "hiatus", "motus", "lapsus", "mordicus", "habitus", "tonus", "stimulus", "focus",
            "crocus", "lupus", "anus", "sanctus", "corpus", "opus", "angélus", "cumulus", "nimbus", "fongus", "gus",
            "plexus", "phallus", "rasibus", "syllabus", "tumulus", "vénus", "rhésus", "sus", "mas", "lys",
            // t
            "huit", "sept", "net", "brut", "but", "chut", "zut", "dot", "mat", "ouest", "est", "août", "yaourt", "rut",
            "fat", "kit", "basket", "internet", "test", "toast", "short", "foot", "rapt", "scout", "volt", "watt", "flirt",
            "kilt", "bit", "granit", "transit", "déficit", "accessit", "aconit", "coït", "occiput", "sprint", "match",
            "tarot", "mazout", "ketchup", "huit", "contact", "exact", "direct", "correct", "intact", "compact", "tact",
            "strict", "district", "verdict", "infect", "suspect", "abject", "concept", "abrupt", "transept", "rapt",
            "script", "cobalt", "lest", "zest", "trust", "compost", "twist", "ballast", "kart", "fiat", "spot", "ut",
            // d
            "sud", "bled", "lad", "raid", "stand", "caïd", "celluloïd", "week-end", "plaid", "fjord", "lord", "oued",
            // x
            "dix", "six", "index", "lynx", "larynx", "thorax", "silex", "phénix", "fax", "box", "lux", "relax", "tex-mex",
            "coccyx", "sphinx", "borax", "anthrax", "pharynx", "mox", "ox", "latex", "télex", "codex", "vortex", "cortex",
            "duplex", "triplex", "onyx", "apex", "pyrex", "rex", "ex", "inox", "intox", "détox", "botox",
            // z
            "gaz", "fez", "quiz", "jazz", "blitz", "kibboutz", "hertz", "quartz", "ersatz", "luz", "merguez", "showbiz",
            // p
            "stop", "cap", "cep", "slip", "top", "hop", "hip", "clip", "rap", "jeep", "scalp", "handicap", "gp", "flip",
            "flop", "pop", "hip-hop", "zip", "ship", "group", "laptop", "cheap", "croup", "julep",
            // g
            "zigzag", "grog", "gag", "gang", "gong", "erg", "iceberg", "joug", "whig", "bug", "tag", "hamburger", "gag",
            "smog", "blog", "boomerang", "ginseng", "ping", "pong", "bang", "slang",

            // RETOUR D'OMAR SUR #58 v3 (22/11/2026) — la règle part maintenant sur TOUT mot dicté, plus seulement sur
            // un mot mal écrit : chaque consonne finale qui se prononce doit être ici, sinon le professeur reçoit
            // « lettre MUETTE » pour un son qu'on entend.
            // mots-outils et noms communs
            "cet", "jet", "obus", "sas", "hormis", "clap", "fret", "set", "sweat", "versus", "anis", "forceps", "triceps",
            "quadriceps", "laps", "schnaps", "trip", "step", "mérinos", "yod", "kid", "aïd", "mix", "remix", "max",
            // lieux (en début de phrase, la majuscule ne les distingue pas d'un nom commun)
            "hong", "kong", "rodez", "madrid", "suez", "reims", "lens", "texas", "aix", "brest", "budapest", "bucarest",
            "everest", "bagdad", "tchad",
            // prénoms et personnages dont la consonne finale s'entend
            "inès", "ines", "younès", "younes", "ilyès", "ilyes", "anis", "yanis", "jonas", "abbas", "lucas", "mathis",
            "matis", "agnès", "clovis", "idriss", "elias", "ilias", "alexis", "boris", "doris", "francis", "curtis",
            "marcus", "titus", "brutus", "cyrus", "darius", "marius", "carlos", "david", "mohamed", "ahmed", "rachid",
            "walid", "farid", "saïd", "said", "mourad", "majid", "hamid", "khalid", "mahmoud", "daoud", "fouad", "souad",
            "alfred", "ingrid", "astrid", "sigrid", "sinbad", "félix", "felix", "astérix", "asterix", "obélix", "obelix",
            "alex", "marx", "ajax", "aziz", "berlioz", "mozart", "ernest", "proust",
        };

        /// <summary>
        /// LE « -ENT » N'EST PAS TOUJOURS UN VERBE — retour d'Omar sur #58 (21/11/2026) : la règle « mot de cinq
        /// lettres ou plus en -ent, écrit sans le nt » faisait de « content » écrit « conte » un verbe au pluriel
        /// (« la fin -ent des verbes avec ils ou elles »), alors que le nt de « content » n'est pas muet : on y entend
        /// [ɑ̃]. Même faute pour « parent », « moment », « souvent ». Ces noms, adjectifs et adverbes ne passent
        /// jamais par la règle des verbes ; leur « t » final, lui, reste muet (« conten » pour « content » : la lettre
        /// « t » oubliée, c'est vrai).
        /// </summary>
        private static readonly HashSet<string> NonVerbesEnEnt = new(StringComparer.Ordinal)
        {
            // demandés par Omar
            "content", "parent", "moment", "souvent", "accident", "argent", "client", "serpent", "talent", "patient",
            "prudent", "dent", "vent", "lent",
            // noms
            "agent", "sergent", "régent", "accent", "adolescent", "torrent", "continent", "instrument", "monument",
            "argument", "document", "aliment", "ciment", "piment", "compliment", "sentiment", "régiment", "segment",
            "fragment", "pigment", "testament", "tempérament", "condiment", "sédiment", "détriment", "rudiment",
            "firmament", "filament", "médicament", "parlement", "serment", "tourment", "orient", "occident",
            "incident", "trident", "quotient", "récipient", "ingrédient", "inconvénient", "coefficient", "gradient",
            "arpent", "avent", "onguent", "tournevent", "paravent", "auvent", "contrevent", "engoulevent", "évent",
            "dissident", "chiendent", "pourcent",
            // adjectifs
            "absent", "présent", "récent", "décent", "indécent", "innocent", "urgent", "intelligent", "diligent",
            "indulgent", "évident", "imprudent", "impudent", "insolent", "indolent", "opulent", "succulent", "turbulent",
            "transparent", "apparent", "permanent", "éminent", "imminent", "pertinent", "impertinent", "fréquent",
            "conséquent", "éloquent", "subséquent", "latent", "compétent", "incompétent", "impatient", "conscient",
            "inconscient", "efficient", "clément", "véhément", "strident", "ardent", "fervent", "décadent",
            "omnipotent", "impotent", "magnificent", "malcontent", "mécontent", "cohérent", "incohérent",
            "inhérent", "fluorescent", "phosphorescent", "incandescent", "confident", "excédent", "obédient",
            "afférent", "évident",
            // adverbes
            "comment",
            // retour d'Omar sur #58 v3 (22/11/2026) : noms, adjectifs, prénoms en -ent, et verbes au SINGULIER en
            // -sent / -pent (« il ressent », « il consent », « il se repent ») — leur « n » s'entend, seul le t se tait
            "concurrent", "contingent", "adjacent", "relent", "pénitent", "intermittent", "patent", "virulent",
            "purulent", "corpulent", "truculent", "convalescent", "effervescent", "luminescent", "laurent", "vincent",
            "florent", "ressent", "consent", "repent",
        };

        /// <summary>
        /// LES HOMOGRAPHES — même retour d'Omar : « président » est un nom (le président, t muet, on entend [ɑ̃]) et
        /// un verbe (ils président, nt muet) ; « couvent », « résident », « violent », « excellent », « affluent »,
        /// « convient » aussi. Sans le sens de la phrase, le code ne peut pas savoir lequel l'enfant devait écrire :
        /// il ne dit RIEN sur ces mots, le professeur corrige seul.
        /// </summary>
        private static readonly HashSet<string> HomographesEnEnt = new(StringComparer.Ordinal)
        {
            // demandés par Omar
            "président", "couvent", "résident", "violent", "excellent", "affluent", "convient",
            // même cas : un nom ou un adjectif, et la 3e personne du pluriel d'un verbe (ou du singulier, « il dément »)
            "expédient", "négligent", "différent", "émergent", "influent", "adhérent", "coïncident", "divergent",
            "convergent", "équivalent", "précédent", "somnolent", "confluent", "détergent", "effluent", "ferment",
            "dément", "résurgent", "pressent",
        };

        /// <summary>
        /// Les terminaisons qui ne sont pas celles d'un verbe conjugué avec « ils » ou « elles » : « -ement »,
        /// « -ément » (vêtement, élément, lentement), « -amment », « -emment » (savamment, prudemment). Et
        /// « -vient », « -tient » (il vient, il tient, il convient) : un verbe au singulier, dont le « n » s'entend.
        /// </summary>
        private static bool PasUnVerbeEnEnt(string mot) =>
            NonVerbesEnEnt.Contains(mot)
            || mot.EndsWith("ement", StringComparison.Ordinal)
            || mot.EndsWith("ément", StringComparison.Ordinal)
            || mot.EndsWith("amment", StringComparison.Ordinal)
            || mot.EndsWith("emment", StringComparison.Ordinal)
            || mot.EndsWith("vient", StringComparison.Ordinal)
            || mot.EndsWith("tient", StringComparison.Ordinal);

        /// <summary>
        /// Un mot de la même famille où la lettre muette S'ENTEND, avec son propre son — seulement ceux dont on est
        /// sûr. Pas de « loup » → « louve » (on entend un v, pas un p), ni « rang » → « ranger » (un j, pas un g) :
        /// sans mot sûr, le fait n'en donne pas.
        /// </summary>
        private static readonly Dictionary<string, string> Famille = new(StringComparer.Ordinal)
        {
            ["chat"] = "chaton", ["rat"] = "raton", ["petit"] = "petite", ["grand"] = "grande", ["gros"] = "grosse",
            ["lait"] = "laitier", ["dent"] = "dentiste", ["bord"] = "border", ["vert"] = "verte",
            ["gris"] = "grise", ["sport"] = "sportif", ["tard"] = "tarder", ["retard"] = "retarder", ["chaud"] = "chaude",
            ["froid"] = "froide", ["long"] = "longue", ["dos"] = "dossier", ["camp"] = "camper", ["galop"] = "galoper",
            ["bras"] = "brassard", ["gras"] = "grasse", ["bas"] = "basse", ["haut"] = "haute", ["fort"] = "forte",
            ["court"] = "courte", ["plat"] = "plate", ["fruit"] = "fruitier", ["toit"] = "toiture", ["pot"] = "poterie",
            ["sabot"] = "saboter", ["chocolat"] = "chocolaté", ["blond"] = "blonde", ["rond"] = "ronde", ["lourd"] = "lourde",
            ["profond"] = "profonde", ["bavard"] = "bavarde", ["content"] = "contente", ["méchant"] = "méchante",
            ["éléphant"] = "éléphanteau", ["chant"] = "chanter", ["saut"] = "sauter", ["bond"] = "bondir",
            ["tapis"] = "tapisser", ["drap"] = "draper", ["climat"] = "climatiseur", ["lit"] = "literie",
            ["trot"] = "trotter", ["front"] = "frontal", ["goût"] = "goûter", ["regard"] = "regarder", ["port"] = "porter",
            ["accord"] = "accorder", ["marchand"] = "marchande", ["cuit"] = "cuite", ["nuit"] = "nuitée",
            ["sang"] = "sanguin", ["vent"] = "venteux",
            ["gourmand"] = "gourmande", ["mont"] = "montagne", ["muet"] = "muette", ["sot"] = "sotte",
            ["idiot"] = "idiote",
            // retest KO #58 du 22/11/2026 (« riz ») — la lettre s'y entend avec son propre son
            ["riz"] = "rizière", ["début"] = "débuter", ["bruit"] = "bruiter", ["abricot"] = "abricotier",
            ["deux"] = "deuxième", ["vingt"] = "vingtaine", ["cent"] = "centaine",
            // pluriels à deux lettres muettes (retour d'Omar sur #58 v3) : « enfants » → « enfantin » pour le t
            ["enfant"] = "enfantin",
        };

        private static bool EstVoyelle(char c) => Voyelles.Contains(c);

        /// <summary>
        /// La fin MUETTE d'un mot écrit en minuscules : la ou les consonnes finales qui ne se prononcent pas (« t » de
        /// « chat », « ps » de « temps »), le « e » ou le « es » final, ou « nt » d'un verbe en « -ent ». Vide si on
        /// ne peut pas l'affirmer.
        /// </summary>
        public static string FinMuette(string mot)
        {
            if (mot.Length < 2 || FinPrononcee.Contains(mot) || mot.Any(c => !char.IsLetter(c))) return string.Empty;

            // « -es » et « -e » : « les », « mes », « que » se prononcent — trois lettres au moins, et pas « que ».
            if (mot.Length >= 4 && mot.EndsWith("es", StringComparison.Ordinal)) return "es";
            if (mot.Length >= 3 && mot[^1] == 'e' && mot != "que") return "e";

            // Une consonne finale après un « c » (« contact », « respect ») se prononce souvent : on s'abstient.
            var debut = mot.Length;
            while (debut > 0 && ConsonnesMuettes.Contains(mot[debut - 1])) debut -= 1;
            if (debut == mot.Length || debut == 0 || mot[debut - 1] == 'c') return string.Empty;

            // « -ing » des mots anglais (« parking ») : le g s'entend un peu ; on s'abstient.
            if (mot.EndsWith("ing", StringComparison.Ordinal)) return string.Empty;

            return mot[debut..];
        }

        /// <summary>Le mot sans sa fin muette.</summary>
        private static string Radical(string mot) => mot[..^FinMuette(mot).Length];

        /// <summary>
        /// Un « e » muet ne l'est vraiment que derrière une voyelle (« amie », « joie », « rue ») : derrière une
        /// consonne, il la fait sonner (« petite », « porte »), et « petit » pour « petite » s'entend.
        /// </summary>
        private static bool EVraimentMuet(string lettres, string avant) =>
            !lettres.StartsWith('e') || (avant.Length > 0 && EstVoyelle(avant[^1]));

        /// <summary>L'écart de ce mot, s'il ne tient QU'À une fin muette ; null sinon.</summary>
        public static Ecart? Lire(string dicte, string copie)
        {
            if (dicte.Length == 0 || copie.Length == 0 || dicte == copie) return null;

            // Nom ou verbe ? Sans la phrase, on ne sait pas : rien (« président », « couvent »).
            if (HomographesEnEnt.Contains(dicte)) return null;

            // « -ent » d'un verbe au pluriel : « mangent » écrit « mange ». Jamais pour « content », « moment »… :
            // leur nt ne se tait pas ; ils continuent plus bas comme tout autre mot (seul leur « t » est muet).
            if (dicte.Length >= 5 && dicte.EndsWith("ent", StringComparison.Ordinal) && copie == dicte[..^2]
                && !PasUnVerbeEnEnt(dicte))
            {
                return new Ecart(dicte, copie, Sorte.Oubliee, "nt", string.Empty);
            }

            var finDicte = FinMuette(dicte);
            var finCopie = FinMuette(copie);

            // Oubliée : « cha » pour « chat », « pomme » pour « pommes ».
            if (dicte.StartsWith(copie, StringComparison.Ordinal))
            {
                var manque = dicte[copie.Length..];
                return finDicte.EndsWith(manque, StringComparison.Ordinal) && EVraimentMuet(manque, copie)
                    ? new Ecart(dicte, copie, Sorte.Oubliee, manque, string.Empty)
                    : null;
            }

            // En trop : « chats » pour un seul « chat ».
            if (copie.StartsWith(dicte, StringComparison.Ordinal))
            {
                var trop = copie[dicte.Length..];
                return finCopie.EndsWith(trop, StringComparison.Ordinal) && EVraimentMuet(trop, dicte)
                    && !FinPrononcee.Contains(copie)
                    ? new Ecart(dicte, copie, Sorte.EnTrop, trop, string.Empty)
                    : null;
            }

            // Remplacée : « chas » ou « chad » pour « chat », « li » + « e » pour « lit ».
            var radical = Radical(dicte);
            if (finDicte.Length > 0 && finCopie.Length > 0 && radical == Radical(copie)
                && EVraimentMuet(finDicte, radical) && EVraimentMuet(finCopie, radical))
            {
                return new Ecart(dicte, copie, Sorte.Remplacee, finDicte, finCopie);
            }

            return null;
        }

        /// <summary>
        /// Les écarts de lettres muettes de toute la copie, mot à mot, sans doublon — SEULEMENT pour un mot du
        /// lexique sûr (#58 v5, voir <see cref="LexiqueMuet"/>) : la lettre en cause doit être l'une de ses lettres
        /// muettes sûres ; une lettre en trop, la marque du pluriel (« s », « x ») d'un mot connu.
        /// </summary>
        public static IReadOnlyList<Ecart> Ecarts(string? dicte, string? copie)
        {
            var surs = MotsSurs(dicte);
            if (surs.Count == 0) return [];

            return EcartsDictee.MotsMalEcrits(dicte, copie)
                .Select(p => Lire(p.Dicte, p.Copie))
                .OfType<Ecart>()
                .Where(e => surs.TryGetValue(e.Dicte, out var sures)
                    && (e.Sorte == Sorte.EnTrop
                        ? e.Lettres is "s" or "x"
                        : sures.Length > 0 && sures.EndsWith(e.Lettres, StringComparison.Ordinal)))
                .DistinctBy(e => (e.Dicte, e.Copie))
                .ToList();
        }

        /// <summary>
        /// Le fait du tour pour une correction de dictée en FRANÇAIS, ou null s'il n'y a aucune lettre muette en cause.
        /// Sans crochet fermant avant la fin : il ne s'affiche jamais.
        /// </summary>
        public static string? Fait(string? dicte, string? copie)
        {
            var ecarts = Ecarts(dicte, copie);
            if (ecarts.Count == 0) return null;

            var lignes = new StringBuilder();
            foreach (var e in ecarts)
            {
                lignes.Append("\n- ").Append(Ligne(e));
            }

            return "[Vérifié par l'application — LETTRES MUETTES dans sa copie. Une lettre muette ne se prononce pas : "
                + "on ne l'entend JAMAIS, même en écoutant très bien. Ce n'est donc pas son oreille qui s'est trompée."
                + lignes
                + "\nPour ces mots-là, ne dis JAMAIS qu'il l'entend ou qu'il aurait dû l'entendre, ne lui demande pas "
                + "d'écouter la fin du mot ni s'il l'entend, et ne découpe pas le mot pour faire sonner cette lettre : ce "
                + "serait lui apprendre une fausse prononciation. DIS-LUI toi-même qu'elle ne s'entend pas, qu'elle se retient en regardant "
                + "bien le mot, ou qu'elle se trouve grâce à un mot de la même famille où on l'entend, quand il y en a un.]";
        }

        /// <summary>
        /// LA RÈGLE VAUT POUR TOUS LES MOTS DICTÉS, PAS SEULEMENT POUR CEUX QUE LA COPIE PERMET DE COMPARER —
        /// retest KO #58 d'Adam, le 22/11/2026. Dictée « lit, sac, robe, vélo, moto, riz, nid » reprise à la séance
        /// suivante, avec une copie où « riz » n'avait aucun mot en face : <see cref="Fait"/> ne trouvait donc aucun
        /// écart, rien ne partait, et le professeur a expliqué seul « Pour écrire « riz », il faut trois sons : « r »,
        /// « i », « z » », puis « à la fin, on entend un petit « z », comme dans « zoo » ». Même fausse règle que
        /// « cha-t » : une lettre muette présentée comme un son.
        ///
        /// Ici le code ne regarde que le TEXTE DICTÉ : chaque mot du <see cref="LexiqueMuet">lexique sûr</see> que
        /// l'élève n'a pas écrit tel quel — c'est de ceux-là que la correction va parler. Les mots déjà décrits par
        /// <see cref="Fait"/> (copie comparable) n'y sont pas repris.
        /// </summary>
        public static IReadOnlyList<(string Mot, string Lettres)> FinsMuettesDictees(string? dicte, string? copie) =>
            LireLaDictee(dicte, copie).Select(f => (f.Mot, f.Lettres)).ToList();

        /// <param name="Ecrit">Ce qu'il a écrit à sa place, s'il lui ressemble ; null s'il n'est pas dans sa copie.</param>
        private sealed record FinDictee(string Mot, string Lettres, string? Ecrit);

        // =====================================================================================================
        // #58 v5 — UN LEXIQUE SÛR, ET RIEN EN DEHORS (décision du coordinateur, 22/11/2026, même principe que
        // « des consignes plutôt que des filtres »). Les v3 et v4 partaient de « toute consonne finale est muette »
        // et retiraient les exceptions par listes (FinPrononcee, NomsPropresMuets, PrononceesAmbigues, MotsOutils) :
        // chaque tour, de nouveaux cas passaient (prénoms en tête de phrase, « je sens », « tarot », « Alexis »,
        // « Lucas », « obus »…), et le fait inverse « la dernière lettre SE PRONONCE » inventait des prononciations.
        // On renverse : le code n'affirme « lettre MUETTE » QUE pour un mot de ce lexique (noms communs, adjectifs
        // et quelques verbes très courants de l'école primaire, dont la fin se tait sans aucun doute), leurs
        // pluriels réguliers en -s / -x, et les verbes en -ent juste après « ils » / « elles ». Tout autre mot :
        // le code ne dit RIEN, ni muet ni prononcé ; la consigne commune dit au professeur de ne pas en parler.
        // =====================================================================================================

        private static Dictionary<string, string> Lexique(params (string Lettres, string Mots)[] groupes)
        {
            var lexique = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (lettres, mots) in groupes)
            {
                foreach (var mot in mots.Split(' ', StringSplitOptions.RemoveEmptyEntries)) lexique[mot] = lettres;
            }

            return lexique;
        }

        /// <summary>
        /// LE LEXIQUE SÛR : le mot (en minuscules) → ses lettres finales muettes. Pas de nom propre, pas de mot
        /// dont la fin s'entend parfois (« ananas », « fils », « os », « tous », « six », « but », « août », « nord »,
        /// « vingt » : on entend son t dans « vingt et un »), pas de mot-outil.
        /// </summary>
        private static readonly Dictionary<string, string> LexiqueMuet = Lexique(
            ("t", "chat rat lit petit enfant nuit minuit lait toit pot mot bout fruit biscuit sport port fort court "
                + "plat chocolat abricot escargot robot haricot tricot sabot début bruit goût éléphant chant saut front "
                + "climat dent vent parent serpent argent moment content méchant gant jouet poulet bonnet robinet "
                + "muguet perroquet sifflet carnet navet forêt soldat avocat haut vert idiot dort sort part met dit rit "
                + "voit boit"),
            ("d", "nid pied grand blond rond lourd chaud froid bord sourd bavard renard canard lézard léopard homard "
                + "brouillard retard regard tard bond fond marchand gourmand crapaud nœud noeud accord prend vend rend "
                + "attend entend répond descend"),
            ("z", "riz nez"),
            ("s", "souris tapis gros gris bras dos bois jus repas radis colis tas bas gras palais marais mauvais frais "
                + "épais fois mois pois cours concours secours discours français anglais"),
            ("x", "prix noix voix croix choix deux faux doux roux jaloux heureux peureux joyeux curieux paresseux vieux "
                + "chevaux yeux"),
            ("p", "loup drap camp champ galop sirop coup"),
            ("g", "long sang rang étang poing coing hareng"),
            ("gt", "doigt"),
            ("ts", "puits"),
            ("ps", "temps corps"),
            ("ds", "poids"));

        /// <summary>
        /// Les noms et adjectifs courants dont la fin S'ENTEND (une voyelle, un r, un l…) : seul leur PLURIEL en
        /// -s / -x a une lettre muette, la marque du pluriel (« robes », « vélos », « bateaux »). Jamais un mot
        /// dont le singulier + s fait un autre mot qui se prononce (« fil » / « fils »).
        /// </summary>
        private static readonly HashSet<string> SingulierQuiSEntend = new(
            ("vélo moto robe ami amie école table pomme fleur livre maison garçon fille sac lac bol ballon crayon "
                + "cahier stylo papa maman frère sœur soeur mur porte fenêtre chien lapin cochon mouton poule vache "
                + "oiseau bateau gâteau chapeau cadeau château jeu feu cheveu chou bijou genou caillou hibou arbre "
                + "feuille tomate carotte banane poire cerise fraise orange citron train avion voiture copain copine "
                + "élève maître classe jardin chemin route rue ville image page ligne lettre phrase histoire dessin "
                + "main tête jambe bouche oreille étoile lune soleil nuage montagne rivière plage poisson rose jaune "
                + "rouge bleu noir joli jolie belle beau nouveau petite grande chaise poupée balle")
                .Split(' ', StringSplitOptions.RemoveEmptyEntries),
            StringComparer.Ordinal);

        // =====================================================================================================
        // #58 v6 — LA LIAISON (retour d'Omar sur la v5, 22/11/2026). « Deux amis » se dit « deu-z-amis » : le x de
        // « deux » S'ENTEND devant une voyelle. La v5 disait « le x final est MUET » pour « deux » écrit « deu » ou
        // « deuz », et le professeur l'affirmait à un enfant qui venait justement de l'entendre. Même chose pour
        // « petit enfant », « grand arbre », « gros ours », « vieux amis », « de temps en temps », « mot à mot ».
        // RÈGLE, la plus simple et sûre : devant un mot qui commence par une voyelle ou un h (on ne distingue pas
        // le h muet du h aspiré : dans le doute, rien), le code ne dit RIEN de la fin d'un mot, SAUF pour un nom
        // du lexique au singulier (la liaison après un nom singulier ne se fait pas : « riz au lait », « un chat
        // orange »), hors des tournures figées. Le moindre signe de ponctuation entre les deux mots coupe la
        // liaison (« Riz, nid, lit. »).
        // =====================================================================================================

        /// <summary>
        /// Les NOMS du lexique (jamais adjectif ni verbe) après lesquels, au singulier, la liaison ne se fait pas.
        /// Pas « temps », « corps », « sang », « fond », « pied », « mot », « bout », « pot » : « de temps à autre »,
        /// « corps et âme », « sang impur », « de fond en comble », « pied-à-terre », « mot à mot », « bout à bout »,
        /// « pot-au-feu » font entendre leur lettre. Pas « lit », « bois », « cours », « part », « plat », « fort » :
        /// aussi un verbe ou un adjectif.
        /// </summary>
        private static readonly HashSet<string> NomsSansLiaison = new(
            ("chat rat enfant nuit minuit lait toit fruit biscuit sport port chocolat abricot escargot robot haricot "
                + "tricot sabot début bruit goût éléphant chant saut front climat dent vent parent serpent argent moment "
                + "gant jouet poulet bonnet robinet muguet perroquet sifflet carnet navet forêt soldat avocat "
                + "nid bord renard canard lézard léopard homard brouillard retard regard bond crapaud nœud noeud accord "
                + "riz nez souris tapis bras dos jus repas radis colis tas palais marais fois mois pois concours secours "
                + "discours prix noix voix croix choix loup drap camp champ galop sirop coup rang étang poing coing hareng "
                + "doigt puits poids")
                .Split(' ', StringSplitOptions.RemoveEmptyEntries),
            StringComparer.Ordinal);

        /// <summary>
        /// Les déterminants qui disent qu'un nom en -s / -x / -z (« tapis », « prix », « riz ») est au SINGULIER :
        /// sans eux, « les tapis usés » peut faire la liaison du pluriel.
        /// </summary>
        private static readonly HashSet<string> DeterminantsSinguliers = new(StringComparer.Ordinal)
        {
            "le", "la", "l", "un", "une", "du", "au", "ce", "cet", "cette", "mon", "ton", "son", "ma", "ta", "sa",
            "notre", "votre", "leur",
        };

        /// <summary>Le mot commence par une voyelle, un y ou un h : une liaison est possible devant lui.</summary>
        private static bool CommenceParUneVoyelle(string mot) =>
            mot.Length > 0 && (EstVoyelle(mot[0]) || mot[0] == 'h');

        /// <summary>
        /// La dernière lettre de ce mot peut s'entendre en LIAISON avec le mot suivant : le code n'en dit rien.
        /// </summary>
        private static bool LiaisonPossible(MotLu m)
        {
            if (m.Suivant is null || !CommenceParUneVoyelle(m.Suivant)) return false;

            // Tournure figée « X à X », « X en X » : « dos à dos », « nez à nez », « de rang en rang ».
            if (m.ApresLeSuivant == m.Mot) return true;

            if (!NomsSansLiaison.Contains(m.Mot)) return true;

            // Un nom qui finit par s, x ou z s'écrit pareil au pluriel : il faut un déterminant singulier, ou rien
            // devant lui en tête de phrase (« Riz au lait. »), pour être sûr qu'il est au singulier.
            return m.Mot[^1] is 's' or 'x' or 'z'
                && m.Precedent is not null && !DeterminantsSinguliers.Contains(m.Precedent);
        }

        /// <summary>
        /// Les lettres finales muettes d'un mot dicté, lu dans sa phrase, ou null : le code n'en dit rien (#58 v6 :
        /// rien non plus quand cette lettre peut s'entendre en liaison, voir <see cref="LiaisonPossible"/>).
        /// </summary>
        private static string? LettresSures(MotLu m)
        {
            var lettres = LettresDuMot(m);
            return string.IsNullOrEmpty(lettres) || !LiaisonPossible(m) ? lettres : null;
        }

        /// <summary>
        /// #58 v7 (Omar CORRIGER v6) — LISTE FERMÉE des mots dont la liaison est OBLIGATOIRE devant une voyelle
        /// (déterminants pluriels, nombres, quelques adjectifs placés devant le nom), avec le son qu'elle fait
        /// entendre. Le fait de liaison ne part QUE pour eux : jamais parce qu'un mot manque à
        /// <see cref="NomsSansLiaison"/> (« Le temps est beau », « Un lit immense », « Un mot amical » : rien).
        /// </summary>
        private static readonly Dictionary<string, string> LiaisonsObligatoires = new(StringComparer.Ordinal)
        {
            ["les"] = "z", ["des"] = "z", ["mes"] = "z", ["tes"] = "z", ["ses"] = "z", ["ces"] = "z",
            ["nos"] = "z", ["vos"] = "z", ["leurs"] = "z", ["aux"] = "z",
            ["deux"] = "z", ["trois"] = "z", ["six"] = "z", ["dix"] = "z",
            ["petit"] = "t", ["grand"] = "t", ["petits"] = "z", ["grands"] = "z", ["petites"] = "z", ["grandes"] = "z",
            ["gros"] = "z", ["vieux"] = "z", ["mauvais"] = "z", ["bons"] = "z", ["bonnes"] = "z",
        };

        /// <summary>
        /// Les mots en h ou en y devant lesquels la liaison se fait à coup sûr. Tout autre mot en h ou en y : rien
        /// (« les haricots », « les héros » : h aspiré, pas de liaison).
        /// </summary>
        private static readonly HashSet<string> HOuYSansObstacle = new(StringComparer.Ordinal)
        {
            "yeux", "homme", "hommes", "heure", "heures", "histoire", "histoires", "hiver", "hivers", "herbe", "herbes",
            "habit", "habits", "hôpital", "hôpitaux", "habitant", "habitants", "hirondelle", "hirondelles",
        };

        /// <summary>Le mot de la copie tient lieu du mot dicté : le même, ou le même sans sa fin (« deu », « peti »).</summary>
        private static bool TientLieuDe(string ecrit, string dicte)
        {
            var e = SansAccent(ecrit);
            var d = SansAccent(dicte);
            if (e == d) return true;
            if (e.Length >= 2 && d.StartsWith(e, StringComparison.Ordinal) && d.Length - e.Length <= 2) return true;
            // une seule lettre changée à la fin (« deus » pour « deux »)
            return e.Length == d.Length && e.Length >= 3 && e[..^1] == d[..^1];
        }

        /// <summary>
        /// LA LIAISON ENTENDUE, DITE PAR LE CODE — bout en bout v6 (5bdfd80) : sans fait sur « deux » (« Deux amis »
        /// / « Deu zamis »), le professeur a dit seul « il manque un x, cette lettre ne se prononce pas », puis
        /// « ce z, c'est le s de amis qui se fait entendre ». Deux faussetés.
        /// v7 (Omar CORRIGER v6) : le fait ne part que si (1) le premier mot est dans <see cref="LiaisonsObligatoires"/>
        /// et le mot dicté juste après commence par une voyelle (ou est dans <see cref="HOuYSansObstacle"/>), et
        /// (2) la copie montre la liaison AU BON ENDROIT : le mot de la copie qui SUIT celui qui tient lieu du
        /// premier mot est le son collé au mot suivant (« deu zamis » ; jamais un mot de la dictée), ou les deux
        /// mots sont soudés dans un seul mot de la copie (« deuzamis »). Une copie juste ne donne rien.
        /// </summary>
        public static string? FaitDesLiaisons(string? dicte, string? copie)
        {
            if (string.IsNullOrWhiteSpace(dicte) || string.IsNullOrWhiteSpace(copie)) return null;

            var ecrits = MotsDuTexte(copie).ToList();
            var motsDictes = MotsDuTexte(dicte).Select(SansAccent).ToHashSet(StringComparer.Ordinal);
            var lignes = new List<string>();
            var vus = new HashSet<string>(StringComparer.Ordinal);
            foreach (var m in MotsLus(dicte))
            {
                if (m.Suivant is null || !LiaisonsObligatoires.TryGetValue(m.Mot, out var son)) continue;
                var suivant = m.Suivant;
                if (!(EstVoyelle(suivant[0]) && suivant[0] != 'y') && !HOuYSansObstacle.Contains(suivant)) continue;
                if (!vus.Add($"{m.Mot} {suivant}")) continue;

                var colle = SansAccent(son + suivant);
                var cible = SansAccent(suivant);
                string? ecrit = null;
                var premierJuste = false;
                for (var i = 0; i < ecrits.Count && ecrit is null; i++)
                {
                    var e = SansAccent(ecrits[i]);

                    // soudés : « deuzamis », « petitzoiseaux »
                    if (e.Length > colle.Length && e.EndsWith(colle, StringComparison.Ordinal)
                        && TientLieuDe(e[..^colle.Length], m.Mot))
                    {
                        ecrit = ecrits[i];
                        premierJuste = e[..^colle.Length] == SansAccent(m.Mot);
                        continue;
                    }

                    // séparés : seulement le mot qui SUIT celui qui tient lieu du premier mot
                    if (i + 1 >= ecrits.Count || !TientLieuDe(ecrits[i], m.Mot)) continue;
                    var apres = SansAccent(ecrits[i + 1]);
                    if (apres.Length < 2 || motsDictes.Contains(apres) || !apres.StartsWith(son, StringComparison.Ordinal)) continue;
                    var reste = apres[1..];
                    if (reste == cible
                        || (cible.Length >= 4 && reste[0] == cible[0] && Math.Abs(reste.Length - cible.Length) <= 1))
                    {
                        ecrit = ecrits[i + 1];
                        premierJuste = e == SansAccent(m.Mot);
                    }
                }
                if (ecrit is null) continue;

                var derniere = m.Mot[^1];
                // « petits » : « ts » ; « les », « des » (hors lexique) : la dernière lettre
                var fin = LettresDuMot(m) is { Length: > 0 } l && l[^1] == derniere ? l : derniere.ToString();
                var ligne = $"- « {m.Mot} {suivant} » : il a écrit « {ecrit} ». Le « {son} » qu'il a entendu est une "
                    + $"LIAISON : c'est la dernière lettre de « {m.Mot} », le « {derniere} », qui se lie au mot suivant "
                    + $"(on dit « {m.Mot[..^fin.Length]}-{son}-{suivant} »). "
                    + $"Ici, elle S'ENTEND : ne dis pas qu'elle est muette. À l'écrit, « {suivant} » ne prend pas de "
                    + $"« {son} » au début";
                ligne += premierJuste
                    ? "."
                    : $", et « {m.Mot} » s'écrit avec « {fin} » à la fin.";
                lignes.Add(ligne);
            }

            if (lignes.Count == 0) return null;

            return "[Vérifié par l'application — LIAISON entendue dans sa copie. Ce son ne vient PAS du mot suivant : "
                + "il vient de la dernière lettre du mot d'avant, qui se lie à lui.\n"
                + string.Join("\n", lignes.Take(6))
                + "\nDis-le-lui ainsi : il a bien entendu un son, c'est la liaison ; elle s'écrit à la fin du premier mot.]";
        }

        /// <summary>« zà » → « za » : un enfant n'écrit pas toujours l'accent du petit mot qu'il colle.</summary>
        private static string SansAccent(string mot) =>
            new(mot.Normalize(NormalizationForm.FormD)
                .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                            != System.Globalization.UnicodeCategory.NonSpacingMark)
                .ToArray());

        /// <summary>Les lettres finales muettes d'un mot dicté, sans regarder le mot suivant.</summary>
        private static string? LettresDuMot(MotLu m)
        {
            // Nom propre (majuscule au milieu d'une phrase) ou sigle : jamais.
            if (m.Brut.Count(char.IsUpper) >= 2) return null;
            if (char.IsUpper(m.Brut[0]) && !m.DebutDePhrase) return null;

            var mot = m.Mot;

            // Juste après « ils » / « elles », un mot en -ent est un verbe : « nt » muet. Sauf si c'est aussi un nom,
            // un adjectif ou un mot du lexique (« ils content une histoire », « ils président ») : rien.
            if (m.VerbeAuPlurielSur && mot.Length >= 5 && mot.EndsWith("ent", StringComparison.Ordinal))
            {
                return LexiqueMuet.ContainsKey(mot) || SingulierQuiSEntend.Contains(mot) || PasUnVerbeEnEnt(mot)
                    || HomographesEnEnt.Contains(mot)
                    ? null
                    : "nt";
            }

            if (LexiqueMuet.TryGetValue(mot, out var lettres)) return lettres;

            // Pluriel régulier d'un mot connu : « chats » → ts, « robes » → s, « bateaux » → x.
            if (mot.Length >= 3 && mot[^1] is 's' or 'x')
            {
                var singulier = mot[..^1];
                if (LexiqueMuet.TryGetValue(singulier, out var duSingulier)) return duSingulier + mot[^1];
                if (SingulierQuiSEntend.Contains(singulier)) return mot[^1].ToString();
            }

            // Un mot connu dont la fin s'entend (« robe ») : aucune lettre muette, mais « robes » écrit pour « robe »
            // a bien un « s » muet en trop.
            return SingulierQuiSEntend.Contains(mot) ? string.Empty : null;
        }

        /// <summary>
        /// Les mots du texte dicté dont la fin muette est SÛRE, avec ses lettres (vide pour un mot connu dont la fin
        /// s'entend, « robe »). Un mot lu de deux façons dans le même texte (« le content » et « ils content ») n'y
        /// est pas : dans le doute, rien.
        /// </summary>
        private static Dictionary<string, string> MotsSurs(string? dicte)
        {
            var lus = new Dictionary<string, string?>(StringComparer.Ordinal);
            if (string.IsNullOrWhiteSpace(dicte)) return new Dictionary<string, string>(StringComparer.Ordinal);

            foreach (var m in MotsLus(dicte))
            {
                var lettres = LettresSures(m);
                if (!lus.TryGetValue(m.Mot, out var deja)) lus[m.Mot] = lettres;
                else if (deja != lettres) lus[m.Mot] = null;
            }

            return lus.Where(p => p.Value is not null).ToDictionary(p => p.Key, p => p.Value!, StringComparer.Ordinal);
        }

        private static IReadOnlyList<FinDictee> LireLaDictee(string? dicte, string? copie)
        {
            if (string.IsNullOrWhiteSpace(dicte)) return Array.Empty<FinDictee>();

            var surs = MotsSurs(dicte);
            if (surs.Count == 0) return Array.Empty<FinDictee>();

            var ecrits = MotsDuTexte(copie).ToHashSet(StringComparer.Ordinal);
            var dejaDits = Ecarts(dicte, copie).Select(e => e.Dicte).ToHashSet(StringComparer.Ordinal);

            // Ce qu'il a écrit en face de chaque mot dicté (alignement du tableau), seulement s'il lui ressemble :
            // une copie polluée met « voudrais » en face de « riz », et le citer embrouillerait l'enfant.
            var enFace = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (d, c) in EcartsDictee.MotsMalEcrits(dicte, copie))
            {
                if (!enFace.ContainsKey(d) && Ressemble(d, c)) enFace[d] = c;
            }

            var fins = new List<FinDictee>();
            foreach (var (mot, lettres) in surs)
            {
                if (lettres.Length == 0 || ecrits.Contains(mot) || dejaDits.Contains(mot)) continue;
                fins.Add(new FinDictee(mot, lettres, enFace.GetValueOrDefault(mot)));
            }

            return fins.Take(12).ToList();
        }

        /// <summary>
        /// CE QU'IL A FAIT DE LA FIN MUETTE, dit sans se tromper — retour d'Omar sur #58 v5 : « chate » pour « chat »
        /// recevait « il l'a oublié », alors que le « t » est écrit, suivi d'un « e ». « Oublié » seulement si les
        /// lettres manquent vraiment ; écrites mais suivies d'autres lettres, on dit ce qu'il a ajouté ; écrites à
        /// la fin (« ptit » pour « petit »), rien : c'est ailleurs que le mot n'est pas juste.
        /// </summary>
        private static string EtatDeLaFin(string mot, string lettres, string ecrit)
        {
            var une = lettres.Length == 1;
            if (ecrit.EndsWith(lettres, StringComparison.Ordinal)) return string.Empty;

            // « chate », « chatte » pour « chat » : tout le mot, puis d'autres lettres.
            if (ecrit.StartsWith(mot, StringComparison.Ordinal))
            {
                return (une ? ", il l'a bien écrit" : ", il les a bien écrites")
                    + $", mais il a ajouté « {ecrit[mot.Length..]} » après";
            }

            // « ptite » pour « petit » : les lettres sont là, mais pas à la fin.
            var ou = ecrit.LastIndexOf(lettres, StringComparison.Ordinal);
            if (ou > 0)
            {
                return (une ? ", il l'a écrit, mais suivi" : ", il les a écrites, mais suivies")
                    + $" de « {ecrit[(ou + lettres.Length)..]} »";
            }

            return une ? ", il l'a oublié" : ", il les a oubliées";
        }

        /// <summary>Même première lettre, et pas plus de la moitié de lettres d'écart (« ptit » pour « petit »).</summary>
        private static bool Ressemble(string dicte, string copie) =>
            dicte.Length > 0 && copie.Length > 0 && dicte[0] == copie[0]
            && Math.Abs(dicte.Length - copie.Length) <= Math.Max(1, dicte.Length / 2);

        /// <summary>
        /// LA CONSIGNE GÉNÉRIQUE qui remplace le fait « la dernière lettre SE PRONONCE » (#58 v5) : le professeur ne
        /// parle de lettre muette que sur la foi de l'application. Ajoutée EN DERNIER aux faits d'une correction de
        /// dictée en français, juste avant qu'il parle.
        /// </summary>
        ///
        /// BOUT EN BOUT v5 (39ed629) : la phrase seule ne tenait pas quand l'élève DEMANDE (« Et Laurent et David, on
        /// l'entend ? » → « le d de David est muet », 2 séances sur 3). D'où la conduite à tenir pour un mot hors des
        /// faits : ne pas trancher, et le rappel que bien des dernières lettres s'entendent (exemples volontairement
        /// différents des mots du bout en bout).
        public const string Consigne =
            "[Lettres muettes : ne dis qu'une lettre est muette que si l'application te l'indique ; sinon, n'en parle pas. "
            + "Beaucoup de dernières lettres s'entendent, surtout dans les prénoms (« Agnès », « Félix »). Si l'élève te "
            + "demande si la dernière lettre d'un autre mot s'entend ou est muette (un prénom, par exemple), ne tranche "
            + "pas : ne dis ni qu'elle est muette ni qu'on l'entend ; dis-lui que ce mot s'écrit comme ça et qu'il se "
            + "retient en le regardant bien. Devant une voyelle, la lettre finale PEUT s'entendre dans certains cas "
            + "(« deux amis »). Quand l'application dit qu'une lettre est muette, c'est vrai même devant une voyelle "
            + "(« riz au lait », « un chat orange »). Sinon, n'en parle pas.]";

        /// <summary>
        /// Le fait des lettres finales muettes des mots dictés (voir <see cref="FinsMuettesDictees"/>), ou null s'il
        /// n'y en a aucune. Français seulement, comme <see cref="Fait"/>. Sans crochet fermant avant la fin.
        ///
        /// L'ÉTAT DE LA COPIE DANS CHAQUE LIGNE — retour d'Omar sur #58 v4 : la ligne disait seulement « le z de
        /// la fin est muet », et le professeur a félicité l'enfant pour des mots qu'il n'avait pas écrits juste.
        /// </summary>
        public static string? FaitDesMotsDictes(string? dicte, string? copie)
        {
            var mots = LireLaDictee(dicte, copie);
            if (mots.Count == 0) return null;

            var texte = new StringBuilder("[Vérifié par l'application — LETTRES FINALES MUETTES dans les mots dictés "
                + "qu'il n'a PAS écrits juste. Elles ne se prononcent pas : on ne les entend JAMAIS.");
            foreach (var (mot, lettres, ecrit) in mots)
            {
                var une = lettres.Length == 1;

                texte.Append("\n- « ").Append(mot).Append(" » : ")
                    .Append(ecrit is null ? "on ne trouve pas ce mot écrit juste dans sa copie" : $"il a écrit « {ecrit} »")
                    .Append(" ; ")
                    .Append(une ? $"le « {lettres} » final est MUET" : $"les lettres finales « {lettres} » sont MUETTES")
                    .Append(ecrit is null ? string.Empty : EtatDeLaFin(mot, lettres, ecrit))
                    .Append(" ; ce mot n'est PAS juste.");

                var aide = Aide(mot, lettres);
                if (aide is not null) texte.Append(' ').Append(aide);
            }

            texte.Append("\nQuand tu parles de l'un de ces mots, dis que cette lettre ne s'entend pas et qu'elle se "
                + "retient en regardant bien le mot, ou grâce au mot de la même famille quand il est donné ici. Ne la "
                + "présente JAMAIS comme un son : ne la compte pas parmi les sons du mot, ne dis pas qu'on l'entend à "
                + "la fin, ne la compare pas à un mot où cette lettre se prononce, ne découpe pas le mot pour la "
                + "faire sonner. Ne le félicite pas pour ces mots.");

            return texte.Append(']').ToString();
        }

        // =====================================================================================================
        // #131 — LA DERNIÈRE LETTRE QUI S'ENTEND (retest d'Adam, CE1, 04/12/2026). Dictée « sac. nez. pain. », copie
        // « sa ne pain » : seul « nez » partait en fait (z muet), et le professeur a étendu la règle à toute la copie
        // (« il manque une lettre à la fin de chaque mot, qu'on n'entend pas ») puis « dans « sac », après le son
        // « sa », il y a une lettre qu'on n'entend jamais ». Faux : « sac » se dit « sak ». La consigne générique
        // (« ne dis qu'une lettre est muette que si l'application te l'indique ») ne suffit pas quand un mot muet et
        // un mot sonore sont oubliés côte à côte : le code dit donc AUSSI, pour les mots sûrs, que la lettre s'entend.
        // Lexique FERMÉ (comme LexiqueMuet) : seulement des mots dont la consonne finale se prononce sans doute
        // possible (pas « cahier », pas « fils », pas les verbes en -er / -ir).
        // =====================================================================================================

        /// <summary>Mot dicté → le son de sa dernière lettre, qui S'ENTEND.</summary>
        private static readonly Dictionary<string, string> FinSonore = ConstruireFinSonore(
            ("k", "sac lac bec parc choc truc sec avec bloc roc pic duc coq"),
            ("l", "bol col sol vol ciel miel sel fil avril cheval journal animal bocal seul poil bal"),
            ("r", "mur fleur sœur soeur mer fer ver hiver cher car bar jour tour four cour noir soir bonjour amour "
                + "peur cœur coeur couleur hier fier"),
            ("f", "chef neuf bœuf boeuf œuf oeuf vif soif bref canif"),
            ("s", "bus autobus ours cactus tennis maïs"));

        private static Dictionary<string, string> ConstruireFinSonore(params (string Son, string Mots)[] familles)
        {
            var table = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (son, mots) in familles)
            {
                foreach (var mot in mots.Split(' ', StringSplitOptions.RemoveEmptyEntries)) table[mot] = son;
            }

            return table;
        }

        /// <summary>
        /// Les mots dictés du lexique <see cref="FinSonore"/> que l'élève a écrits SANS leur dernière lettre (« sa »
        /// pour « sac », « mu » pour « mur ») ou avec une autre fin (« sal » pour « sac ») : (mot, lettre, son, écrit).
        /// </summary>
        public static IReadOnlyList<(string Mot, string Lettre, string Son, string Ecrit)> FinsQuiSEntendent(
            string? dicte, string? copie)
        {
            if (string.IsNullOrWhiteSpace(dicte) || string.IsNullOrWhiteSpace(copie)) return [];

            return EcartsDictee.MotsMalEcrits(dicte, copie)
                .Select(p => (Dicte: p.Dicte.ToLowerInvariant(), Copie: p.Copie.ToLowerInvariant()))
                .Where(p => FinSonore.ContainsKey(p.Dicte) && p.Dicte != p.Copie && Ressemble(p.Dicte, p.Copie)
                    && !p.Copie.EndsWith(p.Dicte[^1]))
                .Select(p => (p.Dicte, p.Dicte[^1].ToString(), FinSonore[p.Dicte], p.Copie))
                .DistinctBy(f => f.Item1)
                .Take(12)
                .ToList();
        }

        /// <summary>
        /// Le fait du tour (#131), ou null : pour ces mots-là, la dernière lettre S'ENTEND, ce n'est pas une lettre
        /// muette. Français seulement, comme <see cref="Fait"/>. Envoyé seulement quand un tel mot est mal écrit.
        /// </summary>
        public static string? FaitDesFinsQuiSEntendent(string? dicte, string? copie)
        {
            var mots = FinsQuiSEntendent(dicte, copie);
            if (mots.Count == 0) return null;

            var texte = new StringBuilder("[Vérifié par l'application — DERNIÈRES LETTRES QUI S'ENTENDENT dans des mots "
                + "dictés qu'il n'a pas écrits juste. Ces lettres-là ne sont PAS muettes : on les entend bien.");
            foreach (var (mot, lettre, son, ecrit) in mots)
            {
                texte.Append("\n- « ").Append(mot).Append(" » : il a écrit « ").Append(ecrit).Append(" » ; le « ")
                    .Append(lettre).Append(" » final S'ENTEND : on entend « ").Append(son)
                    .Append(" » à la fin de « ").Append(mot).Append(" ».");
            }

            texte.Append("\nPour ces mots, ne dis JAMAIS que la lettre est muette, qu'on ne l'entend pas ou qu'elle ne se "
                + "prononce pas : fais-lui bien écouter la fin du mot, c'est son oreille qui le guide ici. Ne dis pas non "
                + "plus qu'il manque « une lettre qu'on n'entend pas » à chaque mot : seuls les mots que l'application "
                + "dit muets en ont une.]");

            return texte.ToString();
        }

        private const string MotDuTexte = @"[\p{L}]+(?:-[\p{L}]+)*";

        /// <summary>
        /// Les mots d'un texte, en minuscules, sans ponctuation ; « l'arbre » donne « arbre ». Un mot composé
        /// (« week-end ») reste entier, et <see cref="FinMuette"/> le refuse.
        /// </summary>
        private static IEnumerable<string> MotsDuTexte(string? texte)
        {
            if (string.IsNullOrWhiteSpace(texte)) yield break;

            foreach (System.Text.RegularExpressions.Match m in
                     System.Text.RegularExpressions.Regex.Matches(texte, MotDuTexte))
            {
                yield return m.Value.ToLowerInvariant();
            }
        }

        /// <param name="Mot">En minuscules.</param>
        /// <param name="Brut">Tel qu'écrit dans le texte dicté (majuscules comprises).</param>
        /// <param name="DebutDePhrase">Premier mot du texte, d'une ligne, ou après « . ! ? … : ».</param>
        /// <param name="VerbeAuPlurielSur">« ils » ou « elles » juste avant (pronoms « ne », « se », « les »… permis entre).</param>
        /// <param name="Suivant">Le mot qui suit, en minuscules, s'il n'en est séparé que par des espaces (ni virgule,
        /// ni point, ni apostrophe, ni retour à la ligne) ; null sinon : pas de liaison possible.</param>
        /// <param name="ApresLeSuivant">Le mot d'après, aux mêmes conditions (« mot À mot »), ou null.</param>
        /// <param name="Precedent">Le mot d'avant dans la même phrase, en minuscules, ou null en tête de phrase.</param>
        private sealed record MotLu(
            string Mot, string Brut, bool DebutDePhrase, bool VerbeAuPlurielSur,
            string? Suivant = null, string? ApresLeSuivant = null, string? Precedent = null);

        /// <summary>
        /// Les pronoms qui peuvent se glisser entre le sujet et le verbe : « ils ne mangent », « elles se lavent ».
        /// </summary>
        private static readonly HashSet<string> PetitsMotsDuVerbe = new(StringComparer.Ordinal)
        {
            "ne", "n", "se", "s", "me", "m", "te", "t", "le", "la", "l", "les", "lui", "leur", "y", "en", "nous", "vous",
        };

        private static IEnumerable<MotLu> MotsLus(string texte)
        {
            var trouves = System.Text.RegularExpressions.Regex.Matches(texte, MotDuTexte);

            // Le mot n°i+1, s'il suit le n°i avec seulement des espaces entre eux (sans retour à la ligne).
            string? Lie(int i)
            {
                if (i + 1 >= trouves.Count) return null;
                var entre = texte[(trouves[i].Index + trouves[i].Length)..trouves[i + 1].Index];
                return entre.Length > 0 && entre.All(c => c is ' ' or '\t' or ' ' or ' ')
                    ? trouves[i + 1].Value.ToLowerInvariant()
                    : null;
            }

            var precedents = new List<string>();
            var fin = 0;
            for (var i = 0; i < trouves.Count; i++)
            {
                var m = trouves[i];
                var entre = texte[fin..m.Index];
                var debut = fin == 0 || entre.Contains('\n') || entre.IndexOfAny(['.', '!', '?', '…', ':']) >= 0;

                // Une ponctuation forte coupe le lien « ils … verbe ».
                if (debut) precedents.Clear();

                var mot = m.Value.ToLowerInvariant();
                var sujet = precedents.AsEnumerable().Reverse().SkipWhile(PetitsMotsDuVerbe.Contains).FirstOrDefault();
                var suivant = Lie(i);

                yield return new MotLu(mot, m.Value, debut, sujet is "ils" or "elles",
                    suivant, suivant is null ? null : Lie(i + 1), precedents.LastOrDefault());

                precedents.Add(mot);
                fin = m.Index + m.Length;
            }
        }

        private static string Lettres(string lettres) =>
            lettres.Length == 1 ? $"la lettre « {lettres} »" : $"les lettres « {lettres} »";

        private static string Ligne(Ecart e)
        {
            var aide = e.Sorte == Sorte.EnTrop ? null : Aide(e.Dicte, e.Lettres);

            var constat = e.Sorte switch
            {
                Sorte.Oubliee =>
                    $"« {e.Dicte} » : il a écrit « {e.Copie} ». Il manque {Lettres(e.Lettres)} de la fin, qui "
                    + (e.Lettres.Length == 1 ? "est MUETTE : elle ne s'entend pas" : "sont MUETTES : elles ne s'entendent pas")
                    + $" quand on dit « {e.Dicte} ».",
                Sorte.EnTrop =>
                    $"« {e.Dicte} » : il a écrit « {e.Copie} ». {Majuscule(Lettres(e.Lettres))} en trop "
                    + (e.Lettres.Length == 1 ? "est muette" : "sont muettes")
                    + " : il ne l'a pas entendue, il l'a ajoutée. Explique pourquoi ce mot-là ne la prend pas.",
                // « tems » pour « temps », « doit » pour « doigt » : la fin écrite est le bout de la bonne, il manque
                // la lettre d'avant — on la nomme (retour d'Omar sur #58 v5).
                _ when e.Lettres.Length > e.Ecrites.Length && e.Lettres.EndsWith(e.Ecrites, StringComparison.Ordinal) =>
                    $"« {e.Dicte} » : il a écrit « {e.Copie} ». Il manque {Lettres(e.Lettres[..^e.Ecrites.Length])} "
                    + $"avant le « {e.Ecrites} » final : ce mot finit par « {e.Lettres} », et ces lettres sont toutes "
                    + "MUETTES, elles ne s'entendent pas.",
                _ =>
                    $"« {e.Dicte} » : il a écrit « {e.Copie} ». Il a mis une fin muette (« {e.Ecrites} »), mais ce n'est "
                    + $"pas la bonne : ce mot finit par « {e.Lettres} », muet{(e.Lettres.Length == 1 ? string.Empty : "s")} aussi. "
                    + "Aucune des deux ne s'entend.",
            };

            // L'état de la copie dit en clair (retour d'Omar sur #58 v4 : fausses félicitations).
            constat += " Ce mot n'est donc PAS juste.";
            return aide is null ? constat : $"{constat} {aide}";
        }

        private static string Majuscule(string texte) => char.ToUpperInvariant(texte[0]) + texte[1..];

        private static string? Aide(string mot, string lettres)
        {
            if (lettres is "nt") return "C'est la fin « -ent » des verbes avec « ils » ou « elles », qui ne s'entend pas.";
            if (lettres.StartsWith('e')) return "Le « e » de la fin ne s'entend pas : il se retient.";

            // UN MOT DE LA FAMILLE POUR UNE SEULE LETTRE — retour d'Omar sur #58 v3 : « vingt » (g et t muets) →
            // « vingtaine » ne fait entendre que le t, pas le g. Quand plusieurs lettres se taisent, le mot de la
            // famille n'est donné que pour l'une d'elles, nommée (voir plus bas).
            if (lettres.Length == 1 && Famille.TryGetValue(mot, out var parent) && parent != mot)
            {
                return $"Un mot de la même famille la fait entendre : « {parent} ».";
            }

            if (lettres is "s" or "x")
            {
                return $"Si le mot parle de plusieurs choses, « {lettres} » est la marque du pluriel ; sinon, il fait partie du mot et se retient.";
            }

            // DEUX LETTRES MUETTES DONT LA DERNIÈRE EST « s » OU « x » — même retour : « chats », « enfants »,
            // « petits » (ts) n'avaient aucune aide. La dernière peut être la marque du pluriel ; celle d'avant se
            // retrouve avec le mot de la famille du singulier, quand il est sûr (« chat » → « chaton »).
            if (lettres.Length >= 2 && lettres[^1] is 's' or 'x')
            {
                var derniere = lettres[^1];
                var aide = $"La dernière, « {derniere} » : si le mot parle de plusieurs choses, c'est la marque du "
                    + "pluriel ; sinon, elle fait partie du mot et se retient.";

                var avant = lettres[..^1];
                var singulier = mot[..^1];
                if (avant.Length == 1 && Famille.TryGetValue(singulier, out var parentDuSingulier)
                    && parentDuSingulier != singulier)
                {
                    aide += $" Pour la lettre « {avant} » d'avant, un mot de la même famille la fait entendre : "
                        + $"« {parentDuSingulier} ».";
                }

                return aide;
            }

            return null;
        }
    }
}
