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
        /// LES NOMS PROPRES — retour d'Omar sur #58 v3 : « Inès », « David », « Félix », « Aziz » sortaient « lettre
        /// MUETTE ». Un mot à MAJUSCULE au milieu d'une phrase dictée est un nom propre : le code n'en dit RIEN (la
        /// prononciation des noms propres ne suit pas la règle), sauf ceux-ci, dont on est sûr que la fin se tait.
        /// </summary>
        private static readonly HashSet<string> NomsPropresMuets = new(StringComparer.Ordinal)
        {
            "paris", "louis", "thomas", "nicolas", "denis", "françois", "arnaud", "bernard", "gérard", "richard",
            "édouard", "renaud", "gaspard", "léonard", "robert", "albert", "gilbert", "hubert", "benoît", "vincent",
            "laurent", "florent", "clément", "margot", "bordeaux", "calais", "durand", "dupont",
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

        /// <summary>Les écarts de lettres muettes de toute la copie, mot à mot, sans doublon.</summary>
        public static IReadOnlyList<Ecart> Ecarts(string? dicte, string? copie) =>
            EcartsDictee.MotsMalEcrits(dicte, copie)
                .Select(p => Lire(p.Dicte, p.Copie))
                .OfType<Ecart>()
                .DistinctBy(e => (e.Dicte, e.Copie))
                .ToList();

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
        /// Ici le code ne regarde que le TEXTE DICTÉ : chaque mot qui finit par une consonne muette (même prudence que
        /// <see cref="FinMuette"/>, et jamais un « e ») et que l'élève n'a pas écrit tel quel — c'est de ceux-là que la
        /// correction va parler. Les mots déjà décrits par <see cref="Fait"/> (copie comparable) n'y sont pas repris.
        /// </summary>
        public static IReadOnlyList<(string Mot, string Lettres)> FinsMuettesDictees(string? dicte, string? copie) =>
            FinsDictees(dicte, copie).Select(f => (f.Mot, f.Lettres)).ToList();

        /// <param name="NomPropre">Un nom propre de la liste sûre (« Paris ») : pas d'aide « pluriel ».</param>
        private sealed record FinDictee(string Mot, string Lettres, bool NomPropre);

        private static IReadOnlyList<FinDictee> FinsDictees(string? dicte, string? copie) => LireLaDictee(dicte, copie).Muettes;

        /// <summary>
        /// Les mots de <see cref="FinPrononcee"/> dont la lecture dépend du sens (« os » / « des os », « je vis » /
        /// « une vis », « six » / « six enfants », « but », « août », « fils ») : jamais annoncés « prononcés ».
        /// </summary>
        private static readonly HashSet<string> PrononceesAmbigues = new(StringComparer.Ordinal)
        {
            "os", "vis", "lis", "six", "dix", "huit", "but", "août", "plus", "tous", "est", "as", "fils", "sus", "ès",
            "ex", "ut", "gp", "mœurs", "moeurs", "mas", "net", "fat", "cet",
        };

        private static (IReadOnlyList<FinDictee> Muettes, IReadOnlyList<(string Mot, char Lettre, bool NomPropre)> Prononcees)
            LireLaDictee(string? dicte, string? copie)
        {
            if (string.IsNullOrWhiteSpace(dicte)) return (Array.Empty<FinDictee>(), Array.Empty<(string, char, bool)>());

            var ecrits = MotsDuTexte(copie).ToHashSet(StringComparer.Ordinal);
            var dejaDits = Ecarts(dicte, copie).Select(e => e.Dicte).ToHashSet(StringComparer.Ordinal);

            var fins = new List<FinDictee>();
            var prononcees = new List<(string Mot, char Lettre, bool NomPropre)>();
            foreach (var m in MotsLus(dicte))
            {
                if (ecrits.Contains(m.Mot) || dejaDits.Contains(m.Mot) || HomographesEnEnt.Contains(m.Mot)) continue;

                // Mots-outils (« les », « nous », « dans ») et verbes avec « nous » / « vous » (« allons », « chantez ») :
                // leur fin muette est de la grammaire, pas ce que la correction explique — ils prenaient les 12 places
                // et recevaient l'aide « marque du pluriel » (harnais v4).
                if (MotsOutils.Contains(m.Mot) || m.ApresNousVous) continue;

                // Sigle (« TGV », « USA ») : rien.
                if (m.Brut.Count(char.IsUpper) >= 2) continue;

                var majuscule = char.IsUpper(m.Brut[0]);

                // LA CONSONNE FINALE QUI S'ENTEND, dite aussi — bout en bout v4 : sans fait sur « Inès » (écrit
                // « Iné »), le modèle a conclu seul « le s d'Inès, on ne l'entend pas », et « pour David, le t est
                // muet ». Seulement les mots de la liste sûre, jamais ceux dont la lecture dépend du sens.
                if (FinPrononcee.Contains(m.Mot) && !PrononceesAmbigues.Contains(m.Mot)
                    && ConsonnesMuettes.Contains(m.Mot[^1]))
                {
                    prononcees.Add((m.Mot, m.Mot[^1], majuscule));
                    continue;
                }

                // NOM PROPRE (majuscule au milieu d'une phrase) : rien, sauf la liste sûre.
                var nomPropre = majuscule && (!m.DebutDePhrase || NomsPropresMuets.Contains(m.Mot));
                if (nomPropre && !NomsPropresMuets.Contains(m.Mot)) continue;

                var lettres = FinConsonneMuette(m.Mot, m.VerbeAuPlurielSur);
                if (lettres.Length > 0) fins.Add(new FinDictee(m.Mot, lettres, nomPropre));
            }

            return (fins.DistinctBy(f => f.Mot).Take(12).ToList(), prononcees.DistinctBy(p => p.Mot).Take(6).ToList());
        }

        /// <summary>
        /// Le fait des lettres finales muettes des mots dictés (voir <see cref="FinsMuettesDictees"/>), ou null s'il
        /// n'y en a aucune. Français seulement, comme <see cref="Fait"/>. Sans crochet fermant avant la fin.
        /// </summary>
        public static string? FaitDesMotsDictes(string? dicte, string? copie)
        {
            var (mots, prononcees) = LireLaDictee(dicte, copie);
            if (mots.Count == 0 && prononcees.Count == 0) return null;

            var texte = new StringBuilder("[Vérifié par l'application — ");

            if (mots.Count > 0)
            {
                texte.Append("LETTRES FINALES MUETTES dans les mots dictés. Elles ne se prononcent pas : on ne les entend "
                    + "JAMAIS, quel que soit le mot.");
                foreach (var (mot, lettres, nomPropre) in mots)
                {
                    texte.Append("\n- « ").Append(nomPropre ? Majuscule(mot) : mot).Append(" » : ")
                        .Append(lettres.Length == 1
                            ? $"la lettre « {lettres} » de la fin est MUETTE."
                            : $"les lettres « {lettres} » de la fin sont MUETTES.");

                    var aide = nomPropre ? "C'est un nom propre : elle se retient." : Aide(mot, lettres);
                    if (aide is not null) texte.Append(' ').Append(aide);
                }

                texte.Append("\nQuand tu parles de l'un de ces mots, dis que cette lettre ne s'entend pas et qu'elle se "
                    + "retient en regardant bien le mot, ou grâce au mot de la même famille quand il est donné ici. Ne la "
                    + "présente JAMAIS comme un son : ne la compte pas parmi les sons du mot, ne dis pas qu'on l'entend à "
                    + "la fin, ne la compare pas à un mot où cette lettre se prononce, ne découpe pas le mot pour la "
                    + "faire sonner.");
            }

            if (prononcees.Count > 0)
            {
                texte.Append(mots.Count > 0 ? "\n" : string.Empty)
                    .Append("ATTENTION, toutes les consonnes finales ne sont pas muettes. Dans ces mots dictés, la "
                        + "dernière lettre SE PRONONCE : on l'entend.");
                foreach (var (mot, lettre, nomPropre) in prononcees)
                {
                    texte.Append("\n- « ").Append(nomPropre ? Majuscule(mot) : mot)
                        .Append($" » : le « {lettre} » de la fin s'entend.");
                }

                texte.Append("\nNe dis JAMAIS que cette lettre est muette ni qu'on ne l'entend pas.");
            }

            return texte.Append(']').ToString();
        }

        /// <summary>
        /// La fin muette d'un mot, seulement si ce sont des CONSONNES (« riz » → z, « temps » → ps).
        ///
        /// « -ENT » : « nt » muet SEULEMENT pour un verbe sûr, c'est-à-dire avec « ils » ou « elles » juste avant
        /// (« ils mangent ») — retour d'Omar sur #58 v3 : sur le texte dicté seul, « Laurent », « concurrent »,
        /// « il ressent » sortaient « nt MUETTES… fin -ent des verbes avec ils/elles ». Sinon, seul le « t » est
        /// donné muet (ce qui est vrai de tous ces mots, verbes compris).
        /// </summary>
        private static string FinConsonneMuette(string mot, bool verbeAuPlurielSur)
        {
            if (verbeAuPlurielSur && mot.Length >= 5 && mot.EndsWith("ent", StringComparison.Ordinal)
                && !PasUnVerbeEnEnt(mot))
            {
                return "nt";
            }

            var fin = FinMuette(mot);
            return fin.Length > 0 && fin.All(c => ConsonnesMuettes.Contains(c)) ? fin : string.Empty;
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
        /// <param name="ApresNousVous">« nous » ou « vous » juste avant (même tolérance) : un verbe en -ons / -ez.</param>
        private sealed record MotLu(string Mot, string Brut, bool DebutDePhrase, bool VerbeAuPlurielSur, bool ApresNousVous);

        /// <summary>Les mots-outils à fin muette : jamais dans le fait des mots dictés.</summary>
        private static readonly HashSet<string> MotsOutils = new(StringComparer.Ordinal)
        {
            "les", "des", "mes", "tes", "ses", "ces", "aux", "nos", "vos", "leurs", "nous", "vous", "ils", "et", "est",
            "dans", "sous", "sans", "pas", "mais", "très", "plus", "tous", "chez", "dont", "quand", "alors", "puis",
            "depuis", "jamais", "toujours", "moins", "vers", "avant", "devant", "pendant", "trop", "beaucoup", "après",
            "près", "auprès", "dès", "tant", "autant", "quant", "lorsqu", "parfois", "toutefois", "désormais", "dessous",
            "dessus", "ailleurs", "volontiers", "envers", "travers", "tout", "fait", "font", "sont", "ont", "vont",
            "était", "étaient", "avait", "avaient", "suis", "es", "as", "vais", "vas", "fais", "dois", "doit", "peux",
            "peut", "veux", "veut", "sais", "sait", "quelques", "plusieurs",
        };

        /// <summary>
        /// Les pronoms qui peuvent se glisser entre le sujet et le verbe : « ils ne mangent », « elles se lavent »,
        /// « nous les voyons ». Pas « nous » ni « vous » : ce sont eux qu'on cherche aussi comme sujet (« ils nous
        /// voient » compte donc comme « nous » : le mot est laissé de côté, c'est le choix prudent).
        /// </summary>
        private static readonly HashSet<string> PetitsMotsDuVerbe = new(StringComparer.Ordinal)
        {
            "ne", "n", "se", "s", "me", "m", "te", "t", "le", "la", "l", "les", "lui", "leur", "y", "en",
        };

        private static IEnumerable<MotLu> MotsLus(string texte)
        {
            var precedents = new List<string>();
            var fin = 0;
            foreach (System.Text.RegularExpressions.Match m in
                     System.Text.RegularExpressions.Regex.Matches(texte, MotDuTexte))
            {
                var entre = texte[fin..m.Index];
                var debut = fin == 0 || entre.Contains('\n') || entre.IndexOfAny(['.', '!', '?', '…', ':']) >= 0;

                // Une ponctuation forte coupe le lien « ils … verbe ».
                if (debut) precedents.Clear();

                var mot = m.Value.ToLowerInvariant();
                var sujet = precedents.AsEnumerable().Reverse().SkipWhile(PetitsMotsDuVerbe.Contains).FirstOrDefault();

                yield return new MotLu(mot, m.Value, debut, sujet is "ils" or "elles", sujet is "nous" or "vous");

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
                _ =>
                    $"« {e.Dicte} » : il a écrit « {e.Copie} ». Il a mis une fin muette (« {e.Ecrites} »), mais ce n'est "
                    + $"pas la bonne : ce mot finit par « {e.Lettres} », muet{(e.Lettres.Length == 1 ? string.Empty : "s")} aussi. "
                    + "Aucune des deux ne s'entend.",
            };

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
