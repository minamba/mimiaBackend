using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;
using SchoolWebApp.Domain.Repositories;

namespace SchoolWebApp.Api.Services.Notifications
{
    /// <summary>L'état de la diffusion en cours, ou de la dernière.</summary>
    public class EtatDiffusion
    {
        public bool EnCours { get; set; }

        public string? Sujet { get; set; }

        public int Total { get; set; }

        public int Traites { get; set; }

        public int Envoyes { get; set; }

        public int Echecs { get; set; }

        /// <summary>
        /// Parents ÉCARTÉS sans envoi : le code promo du message ne les concerne pas (déjà utilisé, formule hors du code).
        /// </summary>
        public int Ecartes { get; set; }

        public DateTime? Debut { get; set; }

        public DateTime? Fin { get; set; }

        /// <summary>`ModeDiffusion` : « information » (Message de diffusion, à tous) ou « offres » (Offres et promotions).</summary>
        public string? Mode { get; set; }

        /// <summary>Renseigné si la diffusion s'est arrêtée sur une erreur.</summary>
        public string? Erreur { get; set; }
    }

    /// <summary>
    /// La valeur d'une variable `{{cle}}` d'un message : un texte, et un lien
    /// s'il doit être cliquable (« donner mon avis »).
    /// </summary>
    public record ValeurVariable(string Texte, string? Lien = null);

    public interface IDiffusionService
    {
        /// <summary>L'état courant, pour l'écran qui suit l'avancement.</summary>
        EtatDiffusion Etat { get; }

        /// <summary>
        /// Compose le corps du message à partir du texte saisi.
        ///
        /// Sert à l'aperçu comme à l'envoi : deux compositions différentes
        /// donneraient un aperçu qui ne montre pas ce qui part.
        /// </summary>
        string ComposerCorps(string texte, int nombreImages);

        /// <summary>
        /// Le même corps, les variables `{{cle}}` remplacées. Une variable
        /// inconnue reste visible : dans l'aperçu, c'est une faute de frappe
        /// qui se voit.
        /// </summary>
        string ComposerCorps(string texte, int nombreImages, IReadOnlyDictionary<string, ValeurVariable>? variables);

        /// <summary>
        /// LE MODE « HTML COMPLET » (Min's, le 24/11/2026) : le HTML collé par l'admin (texte terminé par
        /// `HtmlComplet.Marqueur`), nettoyé, ses variables remplacées — `{{lien_desinscription}}` par le lien SIGNÉ du
        /// parent —, le pied légal ajouté si une promotion n'a pas la balise, et les images du site liées par `cid:`.
        /// Le résultat part tel quel (`valeurs[HtmlComplet.Cle]`), sans l'enveloppe du site.
        /// </summary>
        string ComposerHtmlComplet(string texte, IReadOnlyDictionary<string, ValeurVariable>? variables);

        /// <summary>Les variables d'un texte simple — un objet, un titre. Sans HTML.</summary>
        string RemplacerVariables(string? texte, IReadOnlyDictionary<string, ValeurVariable>? variables);

        /// <summary>Le bloc de la liste des pièces jointes, ou une chaîne vide.</summary>
        string ComposerPiecesJointes(IReadOnlyList<string> nomsFichiers);

        /// <summary>
        /// La mention de pied commune à la diffusion et au message à un
        /// parent : le lien vers le site est déjà dans l'enveloppe commune à
        /// tous les mails, celle-ci ajoute le rappel qu'on peut écrire au
        /// support.
        /// </summary>
        string ComposerMentionPied();

        /// <summary>La même mention, suivie du lien « Ne plus recevoir ces messages ».</summary>
        string ComposerMentionPied(string? lienDesabonnement);

        /// <summary>
        /// La mention d'un courriel de cette catégorie : pour les offres (catégorie commerciale, 19/11/2026), elle dit
        /// pourquoi le parent la reçoit (il a accepté) et le lien s'appelle « Me désinscrire » ; sinon, la mention habituelle.
        /// </summary>
        string ComposerMentionPied(string? lienDesabonnement, string? categorie);

        /// <summary>
        /// Lance la diffusion en arrière-plan. Faux si une autre est déjà en
        /// cours — deux diffusions simultanées écriraient deux fois à tout le
        /// monde. `mode` : `ModeDiffusion.Information` (par défaut, à tous) ou `ModeDiffusion.Offres` (aux consentants).
        /// `communes` : des variables identiques pour tous les parents (le code promo, 05/12/2026).
        /// `codeParrain` : remplir `{{code_parrain}}` avec le code de parrainage de CHAQUE parent, créé s'il manque (05/12/2026).
        /// `codePromo` : le code promo du message ; les parents qu'il ne concerne pas sont écartés (05/12/2026).
        /// `blocCodePromo` : le bloc « code promo » mis en valeur (HTML déjà composé, le même pour tous), placé avant la
        /// formule de fin de chaque courriel (Min's 4605, 05/12/2026) ; null : aucun.
        /// </summary>
        bool Lancer(
            string sujet,
            string titre,
            string texte,
            IReadOnlyList<PieceMail> images,
            IReadOnlyList<PieceMail> documents,
            string mode = ModeDiffusion.Information,
            IReadOnlyList<string>? segments = null,
            IReadOnlyDictionary<string, ValeurVariable>? communes = null,
            bool codeParrain = false,
            CodePromoInfo? codePromo = null,
            string? blocCodePromo = null,
            IReadOnlySet<int>? exclus = null);
    }

    /// <summary>
    /// La diffusion d'un message à tous les parents.
    ///
    /// EN ARRIÈRE-PLAN, ET CE N'EST PAS UN CONFORT
    /// -------------------------------------------
    /// Trois cents envois espacés d'un quart de seconde font plus d'une minute.
    /// Une requête HTTP qui dure ce temps-là expire chez le navigateur ou dans
    /// le proxy, l'écran affiche une erreur, et l'administrateur reclique —
    /// alors que l'envoi, lui, continuait. Tout le monde reçoit deux fois.
    ///
    /// L'écran interroge donc l'état pendant que le travail se fait ailleurs.
    ///
    /// SINGLETON, ET UNE SEULE DIFFUSION À LA FOIS. C'est le verrou qui
    /// empêche deux envois concurrents, et il n'a de sens que s'il n'existe
    /// qu'un seul objet.
    ///
    /// UN COURRIEL PAR PARENT, COMPOSÉ POUR LUI — Camara, le 15/09/2026
    /// ----------------------------------------------------------------
    /// Chaque diffusion porte un lien « Ne plus recevoir ces messages » propre
    /// au parent, et peut dire « Bonjour {{prenom}} ». Le corps n'est donc plus
    /// construit une fois pour tous : il l'est pour chacun, dans la même
    /// connexion SMTP.
    /// </summary>
    public class DiffusionService : IDiffusionService
    {
        /// <summary>
        /// `**gras**`, comme dans un carnet Markdown.
        ///
        /// L'éditeur reste du texte — voir `ComposerCorps` — mais deux
        /// astérisques pour obtenir du gras est un geste que la plupart des
        /// administrateurs connaissent déjà (Slack, WhatsApp), sans qu'aucun
        /// HTML de leur cru n'entre jamais dans le message.
        /// </summary>
        private static readonly Regex Gras = new(@"\*\*(.+?)\*\*", RegexOptions.Compiled);

        /// <summary>
        /// LES LIENS (Camara, le 18/10/2026 : « l'affichage des liens se fait-il
        /// bien ? »). `[voir les formules](https://mimia.fr/tarifs)` : un lien
        /// avec son texte. Appliqué au texte DÉJÀ échappé : l'adresse ne peut
        /// rien ouvrir d'autre qu'un lien http(s).
        /// </summary>
        private static readonly Regex LienNomme = new(
            @"\[([^\]\n]{1,200})\]\((https?://[^\s)<]+)\)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// Une adresse tapée telle quelle — https://… ou www.… — devient cliquable.
        /// La ponctuation qui la suit (« . », « , », « ) »…) reste du texte, et une
        /// adresse déjà dans un lien n'est pas reprise.
        /// </summary>
        private static readonly Regex AdresseNue = new(
            @"(?<![""'=/>\w])((?:https?://|www\.)[^\s<]+?)(?=[.,;:!?)\]]*(?:\s|<|$))",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private const string StyleLien = "color:#e8603c; font-weight:600; text-decoration:underline;";

        /// <summary>
        /// LE BOUTON (Min's, le 22/11/2026 : mail Black Friday, « Voir les
        /// formules » doit être un vrai bouton). Un paragraphe qui ne contient
        /// QUE `[[Voir les formules]](https://mimia.fr/tarifs)` devient un bouton.
        ///
        /// Syntaxe EXPLICITE, doubles crochets : la règle implicite « un lien
        /// seul sur sa ligne = bouton » aurait changé sans prévenir tous les
        /// modèles déjà enregistrés, et `ComposerCorps` sert aussi aux courriels
        /// automatiques et à l'écriture à un parent. Lu sur le texte BRUT (avant
        /// l'échappement) ; texte et adresse sont échappés à la sortie. Une
        /// adresse qui n'est pas http(s) ne correspond pas : le paragraphe suit
        /// le chemin normal et reste du texte.
        /// </summary>
        private static readonly Regex Bouton = new(
            @"^\[\[([^\]\n]{1,80})\]\]\((https?://[^\s()<>""]+)\)$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// LE BOUTON DONT L'ADRESSE EST UNE VARIABLE (04/12/2026, courriel « Paiement refusé ») :
        /// `[[Régler maintenant]]({{lienReglement}})`. L'adresse est celle de la variable (sa partie lien), propre à
        /// chaque parent ; une variable absente, sans lien ou pas en http(s) : le paragraphe n'est pas écrit du tout,
        /// plutôt qu'un bouton qui ne mène nulle part.
        /// </summary>
        private static readonly Regex BoutonVariable = new(
            @"^\[\[([^\]\n]{1,80})\]\]\(\{\{\s*([a-zA-Z_]+)\s*\}\}\)$",
            RegexOptions.Compiled);

        /// <summary>
        /// Le bouton « à l'épreuve d'Outlook » : un tableau avec `bgcolor` (Outlook
        /// ignore le fond et le padding d'un lien seul). Or #f5b301 et texte
        /// #141414, les couleurs du bouton du thème Black Friday du site
        /// (contraste ≈ 10:1). Hauteur 14 + 20 + 14 = 48 px, au-dessus des 44 px
        /// d'une cible tactile.
        ///
        /// `data-adresse-en-texte` (contrôle d'Omar sur le lot groupé, 22/11/2026) : la version TEXTE du courriel garde
        /// l'adresse du bouton, « Voir les formules : https://… » (voir TexteBrut.Depuis) ; sans elle, il ne restait que
        /// « Voir les formules », sans lien, pour qui lit le texte brut.
        /// </summary>
        private static string ComposerBouton(string texte, string adresse) =>
            "<table role=\"presentation\" align=\"center\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" "
            + "style=\"margin:6px auto 24px auto;\"><tr>"
            + "<td align=\"center\" bgcolor=\"#f5b301\" style=\"background-color:#f5b301; border-radius:12px;\">"
            + $"<a href=\"{WebUtility.HtmlEncode(adresse)}\" {TexteBrut.AttributAdresseEnTexte} style=\"display:inline-block; padding:14px 28px; "
            + "font-family:-apple-system,'Segoe UI',Helvetica,Arial,sans-serif; font-size:16px; line-height:20px; "
            + "font-weight:700; color:#141414; text-decoration:none; border-radius:12px;\">"
            + $"{WebUtility.HtmlEncode(texte)}</a>"
            + "</td></tr></table>";

        /// <summary>Les liens d'un bloc de texte déjà échappé.</summary>
        private static string Lier(string contenu)
        {
            // Les liens nommés d'abord : leur adresse ne doit pas être reprise
            // une seconde fois comme adresse nue.
            var liens = new List<string>();
            contenu = LienNomme.Replace(contenu, m =>
            {
                liens.Add($"<a href=\"{m.Groups[2].Value}\" style=\"{StyleLien}\">{m.Groups[1].Value}</a>");
                return $"\u0001{liens.Count - 1}\u0001";
            });

            contenu = AdresseNue.Replace(contenu, m =>
            {
                var adresse = m.Groups[1].Value;
                var cible = adresse.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + adresse : adresse;
                return $"<a href=\"{cible}\" style=\"{StyleLien}\">{adresse}</a>";
            });

            for (var i = 0; i < liens.Count; i++) contenu = contenu.Replace($"\u0001{i}\u0001", liens[i]);
            return contenu;
        }

        /// <summary>
        /// `{{prenom}}`, avec l'espace qui le précède : une variable vide
        /// l'emporte avec elle, et « Bonjour {{prenom}}, » devient « Bonjour, »
        /// plutôt que « Bonjour , ».
        /// </summary>
        private static readonly Regex Variable = new(@"(\s?)\{\{(\w+)\}\}", RegexOptions.Compiled);

        /// <summary>
        /// L'espace devant une variable, sauf si sa valeur commence par une virgule : « {{duree_remise}} {{validite_code}} »
        /// donne « sur le premier mois, valable jusqu’au … » et non « mois , valable » (maquettes de Slimane, 05/12).
        /// </summary>
        private static string EspaceAvant(string espace, string valeur) => valeur.StartsWith(',') ? string.Empty : espace;

        private readonly IServiceScopeFactory _scopes;
        private readonly IJetonDesabonnement _jetons;
        private readonly ILogger<DiffusionService> _logger;

        // `object` et non `Lock` : ce dernier est une nouveauté .NET 9, et le
        // projet cible net8.0.
        private readonly object _verrou = new();
        private readonly EtatDiffusion _etat = new();

        public DiffusionService(
            IServiceScopeFactory scopes,
            IJetonDesabonnement jetons,
            ILogger<DiffusionService> logger)
        {
            _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
            _jetons = jetons ?? throw new ArgumentNullException(nameof(jetons));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public EtatDiffusion Etat
        {
            get
            {
                // Copie sous verrou : l'écran lit pendant que la boucle écrit,
                // et rendre l'objet vivant laisserait voir des compteurs
                // incohérents entre deux champs.
                lock (_verrou)
                {
                    return new EtatDiffusion
                    {
                        EnCours = _etat.EnCours,
                        Sujet = _etat.Sujet,
                        Total = _etat.Total,
                        Traites = _etat.Traites,
                        Envoyes = _etat.Envoyes,
                        Echecs = _etat.Echecs,
                        Ecartes = _etat.Ecartes,
                        Debut = _etat.Debut,
                        Fin = _etat.Fin,
                        Erreur = _etat.Erreur,
                        Mode = _etat.Mode,
                    };
                }
            }
        }

        public string ComposerCorps(string texte, int nombreImages) =>
            ComposerCorps(texte, nombreImages, null);

        /// <summary>
        /// Le texte saisi devient du HTML sûr.
        ///
        /// TOUT EST ÉCHAPPÉ D'ABORD, puis on réintroduit ce qu'on autorise :
        /// les paragraphes, les images et les variables. L'inverse — laisser
        /// passer le HTML de l'administrateur — marcherait très bien jusqu'au
        /// jour où un copier-coller depuis un traitement de texte injecte des
        /// balises qui cassent la mise en page chez le parent, sans qu'on puisse
        /// le relire après coup.
        /// </summary>
        public string ComposerCorps(
            string texte, int nombreImages, IReadOnlyDictionary<string, ValeurVariable>? variables)
        {
            if (string.IsNullOrWhiteSpace(texte)) return string.Empty;

            var sb = new StringBuilder();

            // Un paragraphe par bloc séparé d'une ligne vide. Les sauts simples
            // deviennent des retours à la ligne : c'est ce qu'attend quelqu'un
            // qui tape dans une zone de texte.
            var blocs = texte.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries);

            foreach (var bloc in blocs)
            {
                // LE BOUTON, AVANT TOUT LE RESTE : le paragraphe entier est remplacé.
                // Les variables du texte (`{{prenom}}`) sont remplacées puis
                // échappées, comme dans le titre.
                if (Bouton.Match(bloc.Trim()) is { Success: true } bouton
                    && RemplacerVariables(bouton.Groups[1].Value, variables).Trim() is { Length: > 0 } texteBouton)
                {
                    sb.AppendLine(ComposerBouton(texteBouton, bouton.Groups[2].Value));
                    continue;
                }

                if (BoutonVariable.Match(bloc.Trim()) is { Success: true } boutonVariable)
                {
                    var texteVariable = RemplacerVariables(boutonVariable.Groups[1].Value, variables).Trim();
                    var adresse = variables is not null
                                  && variables.TryGetValue(boutonVariable.Groups[2].Value, out var valeur)
                        ? valeur.Lien
                        : null;

                    if (texteVariable.Length > 0 && adresse is not null
                        && (adresse.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                            || adresse.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
                    {
                        sb.AppendLine(ComposerBouton(texteVariable, adresse));
                    }

                    continue;
                }

                var contenu = WebUtility.HtmlEncode(bloc.Trim()).Replace("\n", "<br>");

                // LES LIENS, juste après l'échappement et avant le reste : les
                // images insérées plus bas portent une adresse cid: qu'il ne faut
                // pas transformer.
                contenu = Lier(contenu);

                // LE GRAS, RÉINTRODUIT APRÈS L'ÉCHAPPEMENT LUI AUSSI.
                //
                // `**` ne fait partie d'aucune syntaxe HTML : l'appliquer sur
                // le texte déjà échappé ne risque pas de rouvrir une balise.
                contenu = Gras.Replace(contenu, "<strong>$1</strong>");

                // LES MARQUEURS D'IMAGE, RÉINTRODUITS APRÈS L'ÉCHAPPEMENT.
                //
                // `[image:1]` devient une image liée par son identifiant. Le
                // faire avant l'échappement aurait transformé les chevrons de
                // la balise en entités, et le parent aurait lu le code source.
                for (var i = 1; i <= nombreImages; i++)
                {
                    contenu = contenu.Replace(
                        $"[image:{i}]",
                        $"<img src=\"cid:diffusion{i}\" alt=\"\" "
                        + "style=\"max-width:100%; height:auto; border-radius:12px; margin:6px 0;\">");
                }

                // LES VARIABLES EN DERNIER, et leurs valeurs échappées à leur
                // tour : un prénom saisi par un parent n'est pas du HTML.
                if (variables is { Count: > 0 })
                {
                    contenu = Variable.Replace(contenu, m =>
                    {
                        if (!variables.TryGetValue(m.Groups[2].Value, out var valeur)) return m.Value;

                        return string.IsNullOrEmpty(valeur.Texte)
                            ? string.Empty
                            : EspaceAvant(m.Groups[1].Value, valeur.Texte) + EnHtml(valeur);
                    });
                }

                sb.AppendLine(
                    $"<p style=\"margin:0 0 18px 0; font-size:15px; line-height:1.7; color:#16233a;\">{contenu}</p>");
            }

            return sb.ToString();
        }

        /// <summary>`{{cle}}` dans un HTML complet, avec l'espace qui le précède (comme `Variable`).</summary>
        private static readonly Regex VariableHtml = new(@"(\s?)\{\{\s*(\w+)\s*\}\}", RegexOptions.Compiled);

        /// <summary>Le SIRET de `MentionIdentite`, quelle que soit la façon de l'espacer (`&amp;nbsp;`, espaces…).</summary>
        private static readonly Regex SiretPresent = new(@"924\D{0,12}291\D{0,12}800", RegexOptions.Compiled);

        private static readonly Regex FinDuCorps = new(@"</body\s*>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.RightToLeft);

        private static bool EstLienDesinscription(string cle) =>
            cle.Replace("_", string.Empty).Equals("liendesinscription", StringComparison.OrdinalIgnoreCase);

        /// <summary>Vrai si la position tombe DANS une balise (une valeur d'attribut : `href="{{…}}"`).</summary>
        private static bool DansUneBalise(string html, int position) =>
            position > 0 && html.LastIndexOf('<', position - 1) > html.LastIndexOf('>', position - 1);

        public string ComposerHtmlComplet(string texte, IReadOnlyDictionary<string, ValeurVariable>? variables)
        {
            // NETTOYÉ À CHAQUE COMPOSITION, pas seulement à l'enregistrement : ce qui part est toujours passé par ici.
            // Une 1re fois AVANT les variables : le texte nettoyé n'a plus de chevron dans une valeur d'attribut ni de
            // note en commentaire, donc `DansUneBalise` et la recherche de la balise y sont fiables.
            var html = HtmlComplet.Nettoyer(HtmlComplet.Contenu(texte));

            // LE LIEN SIGNÉ DU PARENT : présent seulement pour une promotion (case cochée), `#` dans l'aperçu.
            var lien = variables is null
                ? null
                : ClesLienDesinscription
                    .Select(cle => variables.TryGetValue(cle, out var v) ? v.Lien : null)
                    .FirstOrDefault(l => !string.IsNullOrEmpty(l));

            // Lue APRÈS le nettoyage : une balise citée dans un commentaire de la maquette ne compte pas.
            var balisePresente = ContientLienDesinscription(html);

            html = VariableHtml.Replace(html, m =>
            {
                var espace = m.Groups[1].Value;
                var cle = m.Groups[2].Value;
                var dansBalise = DansUneBalise(html, m.Groups[2].Index);

                if (EstLienDesinscription(cle))
                {
                    // `href="{{lien_desinscription}}"` (maquette de Slimane) : l'ADRESSE ; dans le texte : un lien.
                    if (lien is null) return dansBalise ? espace + "#" : string.Empty;
                    return dansBalise
                        ? espace + WebUtility.HtmlEncode(lien)
                        : espace + $"<a href=\"{WebUtility.HtmlEncode(lien)}\" style=\"color:inherit; text-decoration:underline;\">"
                          + "Se désinscrire</a>";
                }

                // Une variable inconnue reste visible, comme dans le mode texte.
                if (variables is null || !variables.TryGetValue(cle, out var valeur)) return m.Value;

                if (dansBalise) return espace + WebUtility.HtmlEncode(valeur.Lien ?? valeur.Texte);
                return string.IsNullOrEmpty(valeur.Texte) ? string.Empty : EspaceAvant(espace, valeur.Texte) + EnHtml(valeur);
            });

            // Une 2e fois APRÈS les variables (contrôle d'Omar, v2) : ce qui part est jugé tel quel, valeurs comprises.
            html = HtmlComplet.Nettoyer(html);

            if (lien is not null)
            {
                // LE GARDE-FOU DE LA PROMOTION (tâche du 24/11/2026) : sans la balise, le pied commercial complet
                // (consentement, identité, lien signé) est ajouté ; avec la balise mais sans le SIRET, l'identité seule.
                // Le HTML de Slimane porte les deux : rien n'est ajouté, son pied n'apparaît qu'une fois.
                string? ajout = null;
                if (!balisePresente) ajout = ComposerMentionPied(lien, CategorieDesabonnement.Diffusion);
                else if (!SiretPresent.IsMatch(html)) ajout = WebUtility.HtmlEncode(MentionIdentite);

                if (ajout is not null) html = AjouterPied(html, ajout);
            }
            else if (!CompteMimia.IsMatch(html))
            {
                // L'INFORMATION GARDE SON PIED (décision du 24/11/2026, v2) : comme en mode texte, « Vous recevez ce
                // message parce que vous avez un compte Mimia… » est ajouté si le HTML ne le dit pas déjà.
                html = AjouterPied(html, ComposerMentionPied());
            }

            return HtmlComplet.LierImagesDuSite(AdressesEnTexte(html));
        }

        /// <summary>
        /// La phrase du pied d'information elle-même (« … parce que vous avez un compte Mimia »), quelle que soit
        /// l'espace entre les mots. Contrôle d'Omar, v3 : la v2 cherchait « compte Mimia » seul, et « Connectez-vous à
        /// votre compte Mimia » dans le corps du mail suffisait à faire disparaître le pied.
        /// </summary>
        private static readonly Regex CompteMimia = new(
            string.Join(@"(?:\s|&nbsp;|&#160;|&#xa0;|\xa0)+", "parce", "que", "vous", "avez", "un", "compte", "Mimia"),
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>Un commentaire (laissé tel quel), ou un lien `&lt;a …&gt;…&lt;/a&gt;`.</summary>
        private static readonly Regex LienOuCommentaire = new(
            @"<!--.*?-->|<a\b(?<attributs>[^>]*)>(?<texte>.*?)</a\s*>",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);

        private static readonly Regex AdresseHttp = new(
            @"\bhref=""(?<adresse>https?://[^""]+)""", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// LA VERSION TEXTE GARDE LES ADRESSES (contrôle d'Omar, v2 ; règle du 22/11 pour le bouton du mode texte) :
        /// sans cela, « Voir les formules » et « Se désinscrire en un clic » arrivaient SANS adresse dans la partie
        /// texte du courriel. Chaque lien http(s) qui a un texte visible reçoit `data-adresse-en-texte`, et
        /// `TexteBrut.Depuis` l'écrit « texte : adresse ». Une même adresse n'est écrite qu'une fois (les quatre
        /// formules du tableau mènent à la même page) ; un lien sans texte (une image) n'en reçoit pas.
        /// </summary>
        private static string AdressesEnTexte(string html)
        {
            var dejaEcrites = new HashSet<string>(StringComparer.Ordinal);
            return LienOuCommentaire.Replace(html, m =>
            {
                if (!m.Groups["attributs"].Success) return m.Value;  // un commentaire

                var attributs = m.Groups["attributs"].Value;
                var adresse = AdresseHttp.Match(attributs);
                if (!adresse.Success) return m.Value;

                var visible = WebUtility.HtmlDecode(Regex.Replace(m.Groups["texte"].Value, "<[^>]*>", string.Empty)).Trim();
                if (visible.Length == 0) return m.Value;

                if (attributs.Contains("data-adresse-en-texte", StringComparison.OrdinalIgnoreCase))
                {
                    dejaEcrites.Add(adresse.Groups["adresse"].Value);
                    return m.Value;
                }

                if (!dejaEcrites.Add(adresse.Groups["adresse"].Value)) return m.Value;
                return "<a " + TexteBrut.AttributAdresseEnTexte + m.Value[2..];
            });
        }

        /// <summary>Le pied ajouté, juste avant `&lt;/body&gt;` (ou à la fin s'il n'y en a pas).</summary>
        private static string AjouterPied(string html, string mention)
        {
            var bloc = "<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\">"
                       + "<tr><td align=\"center\" style=\"padding:18px 24px 26px 24px; "
                       + "font-family:-apple-system,'Segoe UI',Helvetica,Arial,sans-serif; font-size:11.5px; line-height:1.6; "
                       + $"color:#a5abb8;\">{mention}</td></tr></table>";

            var fin = FinDuCorps.Match(html);
            return fin.Success ? html.Insert(fin.Index, bloc) : html + bloc;
        }

        public string RemplacerVariables(string? texte, IReadOnlyDictionary<string, ValeurVariable>? variables)
        {
            if (string.IsNullOrEmpty(texte) || variables is not { Count: > 0 }) return texte ?? string.Empty;

            return Variable.Replace(texte, m =>
            {
                if (!variables.TryGetValue(m.Groups[2].Value, out var valeur)) return m.Value;

                return string.IsNullOrEmpty(valeur.Texte)
                    ? string.Empty
                    : EspaceAvant(m.Groups[1].Value, valeur.Texte) + valeur.Texte;
            });
        }

        /// <summary>
        /// LE PRÉNOM D'UN MAIL ENVOYÉ À LA MAIN (Min's, 04/12/2026) : espaces nettoyés (bords et doublons), majuscule
        /// initiale à chaque partie (« jean-pierre » → « Jean-Pierre »), le reste tel quel. Absent : chaîne vide, et
        /// « Bonjour {{prenom}}, » devient « Bonjour, ».
        /// </summary>
        public static string PrenomAffiche(string? prenom)
        {
            if (string.IsNullOrWhiteSpace(prenom)) return string.Empty;

            var propre = Regex.Replace(prenom.Trim(), @"\s+", " ");
            return Regex.Replace(propre, @"(^|[\s\-'’])(\p{Ll})", m => m.Groups[1].Value + m.Groups[2].Value.ToUpperInvariant());
        }

        private static string EnHtml(ValeurVariable valeur) =>
            valeur.Lien is null
                ? WebUtility.HtmlEncode(valeur.Texte)
                : $"<a href=\"{WebUtility.HtmlEncode(valeur.Lien)}\" "
                  + "style=\"color:#e8603c; font-weight:600; text-decoration:underline;\">"
                  + $"{WebUtility.HtmlEncode(valeur.Texte)}</a>";

        /// <summary>
        /// LE LIEN DU SITE EST DÉJÀ DANS L'ENVELOPPE — voir `enveloppe.html`,
        /// qui porte `mimia.fr` en pied sur TOUS les mails, celui-ci compris.
        /// Ce qui manquait à une diffusion ou un message ciblé, c'est
        /// l'adresse du support pour qui a une question suite au message.
        /// </summary>
        public string ComposerMentionPied() => ComposerMentionPied(null);

        public string ComposerMentionPied(string? lienDesabonnement)
        {
            var mention = "Vous recevez ce message parce que vous avez un compte Mimia. "
                          + "Une question ? Écrivez-nous à "
                          + "<a href=\"mailto:support@mimia.fr\" style=\"color:#a5abb8; text-decoration:underline;\">"
                          + "support@mimia.fr</a>.";

            return lienDesabonnement is null
                ? mention
                : mention
                  + $"<br><a href=\"{WebUtility.HtmlEncode(lienDesabonnement)}\" "
                  + "style=\"color:#a5abb8; text-decoration:underline;\">Ne plus recevoir ces messages</a>";
        }

        /// <summary>
        /// L'IDENTITÉ DE L'ANNONCEUR SUR TOUTE PROMOTION (22/11/2026, Othman : art. R526-27 C. com. pour l'entrepreneur
        /// individuel ; un e-mail commercial doit dire clairement pour le compte de qui il part). Mise dans le pied
        /// commercial, elle figure UNE fois sur chaque promotion, quel que soit le texte écrit dans l'admin. Les
        /// informations (case décochée) ne la portent pas : leur pied ne change pas.
        /// </summary>
        public const string MentionIdentite =
            "Minanba Camara, entrepreneur individuel (Mins Corp), Évry-Courcouronnes, SIRET 924 291 800 00010.";

        public string ComposerMentionPied(string? lienDesabonnement, string? categorie)
        {
            if (!CategorieDesabonnement.EstCommerciale(categorie)) return ComposerMentionPied(lienDesabonnement);

            var mention = "Vous recevez ce message parce que vous avez accepté de recevoir les offres et nouveautés "
                          + "de Mimia par e-mail. Une question ? Écrivez-nous à "
                          + "<a href=\"mailto:support@mimia.fr\" style=\"color:#a5abb8; text-decoration:underline;\">"
                          + "support@mimia.fr</a>."
                          + "<br>" + WebUtility.HtmlEncode(MentionIdentite);

            return lienDesabonnement is null
                ? mention
                : mention
                  + $"<br><a href=\"{WebUtility.HtmlEncode(lienDesabonnement)}\" "
                  + "style=\"color:#a5abb8; text-decoration:underline;\">Me désinscrire de ces e-mails</a>";
        }

        /// <summary>
        /// Un message d'information (« Message de diffusion ») ne porte pas de lien de désinscription : `{{lien_desinscription}}` y disparaît
        /// proprement (mieux vaut un blanc que le marqueur brut chez le parent).
        /// </summary>
        public static void RetirerLienDesinscription(IDictionary<string, ValeurVariable> variables)
        {
            foreach (var cle in ClesLienDesinscription) variables[cle] = new ValeurVariable(string.Empty);
        }

        /// <summary>
        /// `{{lien_desinscription}}` — Min's, le 19/11/2026 : le lien de désinscription signé, propre au parent, que le
        /// texte d'un courriel commercial peut placer où il veut (en plus du pied, qui le porte toujours). Les deux
        /// écritures sont acceptées : `lien_desinscription`, demandée pour le modèle Black Friday, et `lienDesinscription`,
        /// dans le style des autres variables (`lienTarifs`, `lienAvis`).
        /// </summary>
        public static readonly IReadOnlyList<string> ClesLienDesinscription = ["lien_desinscription", "lienDesinscription"];

        // Large exprès : avec ou sans espaces, sans tenir compte de la casse — `{{ Lien_Desinscription }}` trahit autant
        // le modèle d'offre réutilisé que la forme exacte.
        private static readonly Regex MarqueurLienDesinscription = new(
            @"\{\{\s*(lien_desinscription|liendesinscription)\s*\}\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        /// <summary>
        /// Vrai si l'un des textes contient `{{lien_desinscription}}` (ou `{{lienDesinscription}}`) : la marque d'un modèle
        /// d'OFFRE (20/11/2026, revue d'Omar). Envoyé à tous comme « Message de diffusion », il est refusé (il doit partir
        /// par « Offres et promotions ») ; envoyé à un parent, il suit la règle des offres (consentement, lien signé).
        /// </summary>
        public static bool ContientLienDesinscription(params string?[] textes) =>
            textes.Any(t => !string.IsNullOrEmpty(t) && MarqueurLienDesinscription.IsMatch(t));

        /// <summary>Le message du refus, le même pour l'écran et pour un appel direct.</summary>
        public const string RefusLienDansInformation =
            "Ce message contient {{lien_desinscription}} : c’est une offre. Cochez « Promotion » (seuls les parents qui ont "
            + "accepté les offres la recevront), ou retirez cette variable pour l’envoyer comme une information.";

        /// <summary>Ajoute la variable du lien de désinscription, si le lien existe (une clé de signature configurée).</summary>
        public static void AjouterLienDesinscription(IDictionary<string, ValeurVariable> variables, string? lien)
        {
            if (string.IsNullOrEmpty(lien)) return;
            foreach (var cle in ClesLienDesinscription) variables[cle] = new ValeurVariable("me désinscrire", lien);
        }

        public string ComposerPiecesJointes(IReadOnlyList<string> nomsFichiers)
        {
            if (nomsFichiers.Count == 0) return string.Empty;

            var sb = new StringBuilder();

            sb.AppendLine(
                "<table role=\"presentation\" width=\"100%\" cellpadding=\"0\" cellspacing=\"0\" border=\"0\" "
                + "style=\"margin:26px 0 0 0; background-color:#faf7f2; border-radius:14px;\">");
            sb.AppendLine("<tr><td style=\"padding:20px 22px;\">");
            sb.AppendLine(
                "<div style=\"font-size:13px; font-weight:600; letter-spacing:0.07em; "
                + "text-transform:uppercase; color:#8b93a3;\">"
                + (nomsFichiers.Count == 1 ? "Document joint" : "Documents joints")
                + "</div>");

            sb.AppendLine("<div style=\"margin-top:10px; font-size:15px; line-height:1.8; color:#16233a;\">");

            foreach (var nom in nomsFichiers)
            {
                sb.AppendLine($"📎 {WebUtility.HtmlEncode(nom)}<br>");
            }

            sb.AppendLine("</div></td></tr></table>");

            return sb.ToString();
        }

        public bool Lancer(
            string sujet,
            string titre,
            string texte,
            IReadOnlyList<PieceMail> images,
            IReadOnlyList<PieceMail> documents,
            string mode = ModeDiffusion.Information,
            IReadOnlyList<string>? segments = null,
            IReadOnlyDictionary<string, ValeurVariable>? communes = null,
            bool codeParrain = false,
            CodePromoInfo? codePromo = null,
            string? blocCodePromo = null,
            IReadOnlySet<int>? exclus = null)
        {
            // Un mode inconnu ne part pas : le contrôleur l'a déjà refusé, ceci est le dernier garde-fou.
            if (ModeDiffusion.Lire(mode) is not { } modeLu)
            {
                throw new ArgumentOutOfRangeException(nameof(mode), mode, "Mode de diffusion inconnu.");
            }

            lock (_verrou)
            {
                // LE VERROU EST ICI, PAS DANS LE CONTRÔLEUR. Un double clic, deux
                // onglets ouverts, un rechargement pendant l'envoi : trois façons
                // d'arriver ici deux fois, et une seule d'y répondre.
                if (_etat.EnCours) return false;

                _etat.EnCours = true;
                _etat.Sujet = sujet;
                _etat.Total = 0;
                _etat.Traites = 0;
                _etat.Envoyes = 0;
                _etat.Echecs = 0;
                _etat.Ecartes = 0;
                _etat.Debut = DateTime.UtcNow;
                _etat.Fin = null;
                _etat.Erreur = null;
                _etat.Mode = modeLu;
            }

            // `Task.Run` sans attendre : la requête HTTP rend la main tout de
            // suite, et l'écran suit l'avancement en interrogeant `Etat`.
            // LES GROUPES DE PARENTS (04/12/2026) : aucun = tous, comme avant.
            var groupes = segments ?? [];
            _ = Task.Run(() => DiffuserAsync(sujet, titre, texte, images, documents, modeLu, groupes, communes, codeParrain, codePromo, blocCodePromo, exclus));

            return true;
        }

        private async Task DiffuserAsync(
            string sujet,
            string titre,
            string texte,
            IReadOnlyList<PieceMail> images,
            IReadOnlyList<PieceMail> documents,
            string mode,
            IReadOnlyList<string> segments,
            IReadOnlyDictionary<string, ValeurVariable>? communes = null,
            bool codeParrain = false,
            CodePromoInfo? codePromo = null,
            string? blocCodePromo = null,
            IReadOnlySet<int>? exclus = null)
        {
            // LE MESSAGE DE DIFFUSION (information, 20/11/2026) : à tous les parents joignables, sans lien de
            // désinscription, sans en-têtes `List-Unsubscribe`, avec la mention habituelle. Les OFFRES, elles, portent
            // tout l'appareil commercial.
            var offres = mode == ModeDiffusion.Offres;

            try
            {
                // PAS DE LIEN, PAS D'ENVOI — pour les OFFRES. Une annonce commerciale sans moyen de
                // s'en désabonner n'a pas à partir chez trois cents parents ; la
                // configuration manquante se voit ici, dans l'écran, au lieu de
                // se découvrir dans les plaintes.
                if (offres && !_jetons.Disponible)
                {
                    const string raison =
                        "Clé de désabonnement absente (Courrier:CleDesabonnement) : la diffusion n'est pas partie.";

                    _logger.LogError("Diffusion « {Sujet} » : {Raison}", sujet, raison);
                    lock (_verrou) { _etat.Erreur = raison; }
                    return;
                }

                using var portee = _scopes.CreateScope();
                var envois = portee.ServiceProvider.GetRequiredService<IEnvoiAutomatiqueRepository>();
                var email = portee.ServiceProvider.GetRequiredService<IServiceEmail>();
                var parrainages = codeParrain
                    ? portee.ServiceProvider.GetRequiredService<ICodesPromoRepository>()
                    : null;

                // LE CODE PROMO (05/12/2026) : chaque parent est vérifié par les règles de l'onglet client. Service absent :
                // la diffusion ne part pas (jamais un code envoyé à qui ne peut pas l'utiliser).
                var ciblage = codePromo is null
                    ? null
                    : portee.ServiceProvider.GetRequiredService<SchoolWebApp.Api.Services.Paiement.ICodePromoMail>();

                // LA MÊME LISTE QUE LE DÉCOMPTE DE L'ÉCRAN (`GET admin/diffusion/destinataires?mode=…`).
                // Restreinte aux groupes cochés s'il y en a (04/12/2026) ; sinon à tous, par le même chemin qu'avant.
                var destinataires = segments.Count == 0
                    ? await envois.GetDestinatairesAsync(mode)
                    : await envois.GetDestinatairesAsync(mode, segments, DateTime.UtcNow);

                // LES PARENTS EXCLUS EN UN CLIC depuis l'avertissement de l'écran (13/12/2026, oui 7231 point 6).
                if (exclus is { Count: > 0 })
                {
                    destinataires = destinataires.Where(d => !exclus.Contains(d.ParentId)).ToList();
                }

                lock (_verrou) { _etat.Total = destinataires.Count; }

                if (destinataires.Count == 0)
                {
                    _logger.LogWarning("Diffusion « {Sujet} » : aucun destinataire.", sujet);
                    return;
                }

                var blocPieces = ComposerPiecesJointes(documents.Select(d => d.NomFichier).ToList());
                var envoyes = 0;
                var echecs = 0;
                var ecartes = 0;

                // UNE CONNEXION POUR TOUTE LA LISTE : la session espace les
                // envois, se reconnecte et renonce si le service ne répond plus.
                await using var session = email.OuvrirSession();

                foreach (var destinataire in destinataires)
                {
                    if (ciblage is not null && await ciblage.ExclusionAsync(codePromo!, destinataire.ParentId) is { } exclusion)
                    {
                        _logger.LogInformation("Diffusion : parent {Parent} ecarte ({Raison}).", destinataire.ParentId, exclusion);
                        ecartes++;
                        lock (_verrou)
                        {
                            _etat.Traites = envoyes + echecs + ecartes;
                            _etat.Ecartes = ecartes;
                        }

                        continue;
                    }

                    // `{{lien_desinscription}}` DANS UNE INFORMATION (Camara, 06/12/2026, sécurité retirée) : un vrai lien,
                    // propre à ce parent, comme dans une offre.
                    var lienDansLeTexte = !offres && _jetons.Disponible && ContientLienDesinscription(sujet, titre, texte);
                    var lienDesinscription = offres || lienDansLeTexte
                        ? _jetons.Lien(destinataire.ParentId, CategorieDesabonnement.Diffusion)
                        : null;

                    var variables = new Dictionary<string, ValeurVariable>
                    {
                        ["prenom"] = new(destinataire.Prenom?.Trim() ?? string.Empty),
                    };
                    if (communes is not null) foreach (var (cle, valeur) in communes) variables[cle] = valeur;

                    // LE CODE DE PARRAINAGE DE CE PARENT (Min's, 05/12/2026) : le sien, créé s'il n'en a pas (même chemin que
                    // l'onglet « Parrainage et code promo », sans doublon). Impossible à lire ou créer : ce parent est compté
                    // en échec et ne reçoit RIEN (jamais un « {{code_parrain}} » brut ni le code d'un autre).
                    if (parrainages is not null)
                    {
                        try
                        {
                            variables[SchoolWebApp.Api.Services.Paiement.ParrainageMail.CleCode] = new(
                                await parrainages.CodeDeParrainageAsync(destinataire.ParentId, destinataire.Prenom?.Trim() ?? string.Empty));
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(ex, "Diffusion : code de parrainage introuvable pour le parent {Parent}, rien envoye.", destinataire.ParentId);
                            echecs++;
                            lock (_verrou)
                            {
                                _etat.Traites = envoyes + echecs + ecartes;
                                _etat.Echecs = echecs;
                            }

                            continue;
                        }
                    }

                    if (offres || lienDansLeTexte) AjouterLienDesinscription(variables, lienDesinscription);
                    else RetirerLienDesinscription(variables);

                    var sujetPersonnel = RemplacerVariables(sujet, variables);

                    var htmlComplet = HtmlComplet.Est(texte);

                    var valeurs = new Dictionary<string, string>
                    {
                        ["titre"] = sujetPersonnel,
                        // Le Titre est du TEXTE, comme le corps (22/11/2026) : échappé
                        // APRÈS les variables, le prénom saisi par un parent compris.
                        ["titreMessage"] = WebUtility.HtmlEncode(RemplacerVariables(titre, variables)),
                        ["corpsMessage"] = htmlComplet ? string.Empty : ComposerCorps(texte, images.Count, variables),
                        ["blocPiecesJointes"] = blocPieces,
                        ["mentionPied"] = offres
                            ? ComposerMentionPied(lienDesinscription, CategorieDesabonnement.Diffusion)
                            : ComposerMentionPied(),
                    };

                    // LE MODE « HTML COMPLET » (24/11/2026) : le HTML collé part tel quel, composé pour ce parent (lien
                    // signé à la place de la balise). La liste, la case Promotion et `List-Unsubscribe` ne changent pas.
                    if (htmlComplet) valeurs[HtmlComplet.Cle] = ComposerHtmlComplet(texte, variables);

                    // LE BLOC « CODE PROMO » (Min's 4605) : avant la formule de fin, comme dans l'aperçu et l'envoi à un parent.
                    if (blocCodePromo is not null) SchoolWebApp.Api.Services.Paiement.BlocCodePromo.Inserer(valeurs, blocCodePromo);

                    bool envoye;

                    try
                    {
                        envoye = await session.EnvoyerAsync(
                            destinataire.Mail,
                            sujetPersonnel,
                            "diffusion",
                            valeurs,
                            images,
                            documents,
                            offres ? _jetons.EnTetes(destinataire.ParentId, CategorieDesabonnement.Diffusion) : null);
                    }
                    catch (Exception ex)
                    {
                        // UNE ADRESSE MORTE NE PRIVE PAS LES SUIVANTS.
                        _logger.LogError(ex, "Diffusion : echec vers le parent {Parent}.", destinataire.ParentId);
                        envoye = false;
                    }

                    if (envoye) envoyes++;
                    else echecs++;

                    lock (_verrou)
                    {
                        _etat.Traites = envoyes + echecs + ecartes;
                        _etat.Envoyes = envoyes;
                        _etat.Echecs = echecs;
                    }
                }

                _logger.LogWarning(
                    "Diffusion ({Mode}) « {Sujet} » terminee : {Envoyes} envoye(s), {Echecs} echec(s), {Ecartes} ecarte(s).",
                    mode, sujet, envoyes, echecs, ecartes);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Diffusion « {Sujet} » : echec general.", sujet);
                lock (_verrou) { _etat.Erreur = ex.Message; }
            }
            finally
            {
                // TOUJOURS RELÂCHÉ, quoi qu'il arrive. Un verrou resté fermé sur
                // une exception interdirait toute diffusion jusqu'au prochain
                // redémarrage, sans que rien ne l'explique.
                lock (_verrou)
                {
                    _etat.EnCours = false;
                    _etat.Fin = DateTime.UtcNow;
                }
            }
        }
    }
}
