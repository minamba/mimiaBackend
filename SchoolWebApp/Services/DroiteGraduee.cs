using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LA DROITE GRADUÉE DU TABLEAU, REDESSINÉE PAR LE CODE — signalement #77 (Adam, CE1, 24/11/2026).
    ///
    /// CE QUI S'EST PASSÉ. Nora place 700 sur une droite graduée en caractères :
    ///
    ///   0        500        1000
    ///   |----------|----------|
    ///         ↑
    ///        700
    ///
    /// La flèche tombe vers 270, AVANT 500. L'élève le relève ; Nora redessine (flèche après 500) en disant
    /// « ce n'est pas une erreur ». La consigne « Jamais de flèche sous un caractère » existait déjà, avec la
    /// raison : placer un caractère sous un autre demande de compter des colonnes, et le modèle compte mal,
    /// systématiquement. Elle n'a pas tenu : une droite graduée SE DESSINE avec une flèche.
    ///
    /// LE PROFESSEUR NOMME, LE CODE PLACE — comme la figure de géométrie (figureGeo.js). Une droite graduée
    /// reconnue dans un bloc [ARDOISE] est entièrement redessinée : graduations également espacées, nombres
    /// centrés sur leur graduation, flèche à la colonne calculée, nombre visé centré sous la flèche. Ce que le
    /// modèle a voulu dire (les nombres) est gardé ; seul ce qu'il ne sait pas faire (les colonnes) est refait.
    ///
    /// CE QUI EST RECONNU, et rien d'autre :
    ///   - une RÈGLE : « |----|----| » (graduations | + ├ ┼ ┤, traits - ─ _), au moins deux graduations ;
    ///   - juste au-dessus ou juste au-dessous, les NOMBRES des graduations, seuls sur leur ligne, en progression
    ///     régulière (0 500 1000). Autant de nombres que de graduations, ou une graduation nommée sur k ;
    ///   - de l'autre côté de la règle (ou sous les nombres du dessous), une ligne de FLÈCHES (↑ ↓ ^) seules,
    ///     puis la ligne des nombres VISÉS, un par flèche, chacun entre le premier et le dernier nombre.
    /// Toute autre forme (« ? » sous la flèche, nombres dans la règle, progression irrégulière, nombre visé hors
    /// de la droite, étiquettes qui se chevauchent) est laissée TELLE QUELLE : dans le doute, on ne touche à rien.
    ///
    /// DANS LE FLUX. Seules les lignes qui POURRAIENT appartenir à une droite (chiffres, espaces, traits,
    /// graduations, flèches) sont retenues, et seulement le temps que la droite se termine : une ligne de texte
    /// part dès sa première lettre, et la balise [ARDOISE] part tout de suite (l'écran dit « au tableau » pendant
    /// l'écriture — voir ardoiseOuverte côté front). Le texte enregistré est le texte redressé : l'historique
    /// relu par le professeur montre la droite que l'élève a vue.
    /// </summary>
    public static partial class DroiteGraduee
    {
        private const string Ouverture = "[ARDOISE]";
        private const string Fermeture = "[/ARDOISE]";

        /// <summary>Au-delà, la droite se replierait sur un téléphone : on resserre les graduations.</summary>
        private const int LargeurMaximum = 44;

        [GeneratedRegex(@"^[ ]*[|+├┼┤](?:[-─_]+[|+├┼┤])+[ ]*$")]
        private static partial Regex Regle();

        [GeneratedRegex(@"^[ ]*\d+(?:,\d+)?(?:[ ]+\d+(?:,\d+)?)*[ ]*$")]
        private static partial Regex LigneDeNombres();

        [GeneratedRegex(@"^[ ]*[↑↓^](?:[ ]+[↑↓^])*[ ]*$")]
        private static partial Regex LigneDeFleches();

        [GeneratedRegex(@"\d+(?:,\d+)?")]
        private static partial Regex Nombre();

        /// <summary>Un caractère qu'une ligne de droite graduée peut contenir.</summary>
        private static bool DeDessin(char c) =>
            char.IsAsciiDigit(c) || c is ' ' or ',' or '|' or '+' or '-' or '─' or '_' or '├' or '┼' or '┤'
                or '↑' or '↓' or '^' or '\r';

        /// <summary>Une ligne qui pourrait appartenir à une droite graduée (une ligne vide aussi).</summary>
        private static bool PeutEnEtre(string ligne) => ligne.All(DeDessin);

        /// <summary>Le texte entier, ses droites graduées redessinées. Même résultat que le flux.</summary>
        public static string Redresser(string? texte) => Redresser(texte, out _);

        public static string Redresser(string? texte, out int redressees)
        {
            var filtre = new Filtre();
            var sortie = filtre.Passer(texte) + filtre.Terminer();
            redressees = filtre.Redressees;
            return sortie;
        }

        /// <summary>
        /// Les lignes d'un passage de tableau, droites graduées redessinées. Même nombre de lignes, dans le même
        /// ordre ; une ligne qui n'appartient à aucune droite reconnue est rendue telle quelle.
        /// </summary>
        public static List<string> RedresserLignes(IReadOnlyList<string> lignes, out int redressees)
        {
            var sortie = lignes.ToList();
            redressees = 0;

            for (var r = 0; r < sortie.Count; r++)
            {
                if (!Regle().IsMatch(sortie[r])) continue;

                foreach (var forme in Formes(r))
                {
                    var dessin = Dessiner(sortie, r, forme);
                    if (dessin is null) continue;

                    var change = false;
                    foreach (var (index, ligne) in dessin)
                    {
                        if (sortie[index] != ligne) change = true;
                        sortie[index] = ligne;
                    }

                    if (change) redressees++;
                    break;
                }
            }

            return sortie;
        }

        /// <summary>Où sont les nombres des graduations, les flèches et les nombres visés, autour de la règle r.</summary>
        private record Forme(int Graduations, int Fleches, int Vises);

        private static IEnumerable<Forme> Formes(int r)
        {
            // Nombres au-dessus : flèches au-dessous, nombres visés encore au-dessous.
            yield return new Forme(r - 1, r + 1, r + 2);
            // Nombres au-dessous : flèches au-dessus (nombres visés au-dessus), ou sous les nombres.
            yield return new Forme(r + 1, r - 1, r - 2);
            yield return new Forme(r + 1, r + 2, r + 3);
        }

        private static bool Existe(IReadOnlyList<string> l, int i) => i >= 0 && i < l.Count;

        private static List<(string Texte, double Valeur)> Nombres(string ligne) =>
            Nombre().Matches(ligne)
                .Select(m => (m.Value, double.Parse(m.Value.Replace(',', '.'), CultureInfo.InvariantCulture)))
                .ToList();

        private static int Retrait(string ligne) => ligne.Length - ligne.TrimStart(' ').Length;

        /// <summary>Les lignes redessinées (index, texte), ou null si la forme n'est pas exactement reconnue.</summary>
        private static List<(int, string)>? Dessiner(IReadOnlyList<string> l, int r, Forme f)
        {
            if (!Existe(l, f.Graduations) || !Existe(l, f.Fleches) || !Existe(l, f.Vises)) return null;
            if (!LigneDeNombres().IsMatch(l[f.Graduations])) return null;
            if (!LigneDeFleches().IsMatch(l[f.Fleches])) return null;
            if (!LigneDeNombres().IsMatch(l[f.Vises])) return null;

            var regle = l[r];
            var graduations = regle.Select((c, i) => (c, i)).Where(x => x.c is '|' or '+' or '├' or '┼' or '┤')
                .Select(x => x.i).ToList();
            var t = graduations.Count;
            var intervalles = t - 1;
            if (intervalles < 1) return null;

            var etiquettes = Nombres(l[f.Graduations]);
            var n = etiquettes.Count;
            if (n < 2 || n > t || intervalles % (n - 1) != 0) return null;
            var pas = intervalles / (n - 1); // une graduation nommée sur « pas »

            // Une progression régulière et croissante, sinon la règle elle-même serait fausse : on ne touche à rien.
            var ecart = etiquettes[1].Valeur - etiquettes[0].Valeur;
            if (ecart <= 0) return null;
            for (var i = 2; i < n; i++)
            {
                if (Math.Abs(etiquettes[i].Valeur - etiquettes[i - 1].Valeur - ecart) > 1e-9) return null;
            }

            var premier = etiquettes[0].Valeur;
            var dernier = etiquettes[^1].Valeur;

            var fleches = l[f.Fleches].Select((c, i) => (c, i)).Where(x => x.c is '↑' or '↓' or '^').ToList();
            var vises = Nombres(l[f.Vises]);
            if (fleches.Count == 0 || vises.Count != fleches.Count) return null;
            if (vises.Any(v => v.Valeur < premier || v.Valeur > dernier)) return null;

            // La largeur d'un intervalle : celle du modèle, assez pour que deux nombres ne se touchent pas, et une
            // droite qui tient sur un téléphone.
            var plusLong = etiquettes.Max(e => e.Texte.Length);
            var minimum = Math.Max(2, (plusLong + 1 + pas - 1) / pas);
            var largeurModele = (int)Math.Round((graduations[^1] - graduations[0]) / (double)intervalles);
            var largeur = Math.Max(minimum, largeurModele);
            if (largeur * intervalles > LargeurMaximum) largeur = Math.Max(minimum, LargeurMaximum / intervalles);
            var longueur = largeur * intervalles;

            // Colonnes relatives à la première graduation.
            var debutEtiquettes = etiquettes
                .Select((e, i) => i * pas * largeur - (e.Texte.Length - 1) / 2).ToList();

            var visesTries = vises
                .Select(v => (v.Texte, Colonne: (int)Math.Round((v.Valeur - premier) / (dernier - premier) * longueur,
                    MidpointRounding.AwayFromZero)))
                .OrderBy(v => v.Colonne).ToList();
            var debutVises = visesTries.Select(v => v.Colonne - (v.Texte.Length - 1) / 2).ToList();

            // Deux nombres qui se chevauchent, ou deux flèches sur la même colonne : illisible, on laisse.
            for (var i = 1; i < n; i++)
            {
                if (debutEtiquettes[i] <= debutEtiquettes[i - 1] + etiquettes[i - 1].Texte.Length) return null;
            }
            for (var i = 1; i < visesTries.Count; i++)
            {
                if (debutVises[i] <= debutVises[i - 1] + visesTries[i - 1].Texte.Length) return null;
            }

            var gauche = Math.Min(debutEtiquettes.Min(), debutVises.Min());
            var retrait = new[] { r, f.Graduations, f.Fleches, f.Vises }.Min(i => Retrait(l[i]));
            var origine = retrait + Math.Max(0, -gauche);

            var graduation = regle.Trim()[0];
            var trait = regle.Trim()[1];
            var fleche = fleches[0].c;

            var nouvelleRegle = new StringBuilder(new string(' ', origine));
            for (var i = 0; i < intervalles; i++) nouvelleRegle.Append(graduation).Append(trait, largeur - 1);
            nouvelleRegle.Append(graduation);

            return
            [
                (r, nouvelleRegle.ToString()),
                (f.Graduations, Placer(origine, etiquettes.Select((e, i) => (debutEtiquettes[i], e.Texte)))),
                (f.Fleches, Placer(origine, visesTries.Select(v => (v.Colonne, fleche.ToString())))),
                (f.Vises, Placer(origine, visesTries.Select((v, i) => (debutVises[i], v.Texte)))),
            ];
        }

        private static string Placer(int origine, IEnumerable<(int Debut, string Texte)> morceaux)
        {
            var ligne = new StringBuilder();
            foreach (var (debut, texte) in morceaux)
            {
                var colonne = origine + debut;
                if (ligne.Length < colonne) ligne.Append(' ', colonne - ligne.Length);
                ligne.Append(texte);
            }

            return ligne.ToString();
        }

        /// <summary>
        /// LE MÊME REDRESSEMENT, DANS LE FLUX. Hors d'un bloc [ARDOISE], tout passe. Dedans, une ligne de texte
        /// passe dès sa première lettre ; une ligne qui pourrait appartenir à une droite (chiffres, traits,
        /// graduations, flèches, ligne vide) est retenue avec ses voisines du même genre, jusqu'à la première
        /// ligne de texte ou la fermeture du bloc. Le groupe est alors redressé et rendu, lignes et fins de ligne
        /// d'origine gardées.
        /// </summary>
        public sealed class Filtre
        {
            private readonly StringBuilder _attente = new();
            private readonly List<(string Ligne, string Fin)> _groupe = [];
            private bool _dansArdoise;
            private bool _ligneLibre;

            /// <summary>Nombre de droites graduées redessinées dans ce flux.</summary>
            public int Redressees { get; private set; }

            public string Passer(string? fragment)
            {
                if (string.IsNullOrEmpty(fragment)) return string.Empty;

                _attente.Append(fragment);
                var sortie = new StringBuilder();

                for (;;)
                {
                    var texte = _attente.ToString();

                    if (!_dansArdoise)
                    {
                        var debut = texte.IndexOf(Ouverture, StringComparison.OrdinalIgnoreCase);
                        if (debut >= 0)
                        {
                            sortie.Append(texte, 0, debut + Ouverture.Length);
                            _attente.Remove(0, debut + Ouverture.Length);
                            _dansArdoise = true;
                            _ligneLibre = false;
                            continue;
                        }

                        // Pas de bloc : tout part, sauf une fin qui pourrait être le début de « [ARDOISE] ».
                        var garde = DebutDe(Ouverture, texte);
                        sortie.Append(texte, 0, texte.Length - garde);
                        _attente.Remove(0, texte.Length - garde);
                        break;
                    }

                    var fin = texte.IndexOf(Fermeture, StringComparison.OrdinalIgnoreCase);
                    var zone = fin >= 0 ? texte[..fin] : texte;

                    // Les lignes complètes de la zone.
                    var consomme = 0;
                    int saut;
                    while ((saut = zone.IndexOf('\n', consomme)) >= 0)
                    {
                        var brute = zone[consomme..saut];
                        var (ligne, finDeLigne) = brute.EndsWith('\r') ? (brute[..^1], "\r\n") : (brute, "\n");
                        Ligne(sortie, ligne, finDeLigne);
                        consomme = saut + 1;
                    }

                    if (fin >= 0)
                    {
                        // La dernière ligne, collée à la fermeture, puis la fermeture.
                        Ligne(sortie, zone[consomme..], string.Empty);
                        sortie.Append(Vider()).Append(texte, fin, Fermeture.Length);
                        _attente.Remove(0, fin + Fermeture.Length);
                        _dansArdoise = false;
                        continue;
                    }

                    _attente.Remove(0, consomme);

                    // Une ligne commencée : elle part dès qu'elle contient une lettre, sauf ce qui pourrait être le
                    // début de « [/ARDOISE] ».
                    var reste = _attente.ToString();
                    var partie = reste[..(reste.Length - DebutDe(Fermeture, reste))];
                    if (_ligneLibre || !PeutEnEtre(partie))
                    {
                        sortie.Append(Vider()).Append(partie);
                        _attente.Remove(0, partie.Length);
                        if (partie.Length > 0) _ligneLibre = true;
                    }

                    break;
                }

                return sortie.ToString();
            }

            /// <summary>Ce qui restait en attente, à la fin du flux. Un bloc jamais refermé est redressé tel quel.</summary>
            public string Terminer()
            {
                var reste = _attente.ToString();
                _attente.Clear();

                if (!_dansArdoise) return reste;

                var sortie = new StringBuilder();
                Ligne(sortie, reste, string.Empty);
                sortie.Append(Vider());
                _dansArdoise = false;
                return sortie.ToString();
            }

            private void Ligne(StringBuilder sortie, string ligne, string fin)
            {
                if (_ligneLibre)
                {
                    sortie.Append(ligne).Append(fin);
                    _ligneLibre = false;
                    return;
                }

                if (PeutEnEtre(ligne))
                {
                    _groupe.Add((ligne, fin));
                    return;
                }

                sortie.Append(Vider()).Append(ligne).Append(fin);
            }

            private string Vider()
            {
                if (_groupe.Count == 0) return string.Empty;

                var lignes = RedresserLignes(_groupe.Select(g => g.Ligne).ToList(), out var redressees);
                Redressees += redressees;

                var sortie = new StringBuilder();
                for (var i = 0; i < lignes.Count; i++) sortie.Append(lignes[i]).Append(_groupe[i].Fin);
                _groupe.Clear();
                return sortie.ToString();
            }

            /// <summary>Longueur de la fin de <paramref name="texte"/> qui commence <paramref name="balise"/>.</summary>
            private static int DebutDe(string balise, string texte)
            {
                for (var n = Math.Min(balise.Length - 1, texte.Length); n > 0; n--)
                {
                    if (balise.StartsWith(texte[^n..], StringComparison.OrdinalIgnoreCase)) return n;
                }

                return 0;
            }
        }
    }
}
