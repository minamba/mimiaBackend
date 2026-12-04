using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SchoolWebApp.Api.Services
{
    /// <summary>
    /// LE TABLEAU NE MONTRE PAS LA RÉPONSE DE LA SUITE — Minsu, le 04/12/2026, signalement #126 (retest lot 16, Adam, CP, Maths,
    /// Nora, 4 fois sur 5) : « [ARDOISE]79, 80, 81, ...[/ARDOISE] Dis-moi le nombre juste après 80. », « 8, 9, 10, ... » pour
    /// « Qu'est-ce qui vient après 9 ? », « 44, 45, 46, ... » pour « après 45 », « 61, 62, 63, ... » pour « après 62 ».
    /// L'exercice ne vérifiait plus rien, et le juge lui-même se taisait (deux questions lues : le trou du tableau, 82, et
    /// « après 80 », 81). Garanti par le code, en sortie, au plus près du modèle (écran, voix, texte enregistré, historique) :
    /// quand le MÊME message demande le nombre qui vient après N (lecture du juge : <see cref="Suites"/>) et que le tableau
    /// écrit une suite ouverte (« …, … ») qui monte du même pas et passe par N puis par la réponse, la suite est coupée juste
    /// après N : « 79, 80, ... ». « 9, 10, 11, ... » pour « après 11 » ne change pas. Rien d'autre ne bouge (ni « avant N »,
    /// ni une suite fermée, ni un tableau sans suite).
    ///
    /// Flux : le texte passe sans retard jusqu'à un [ARDOISE] ; le bloc est retenu jusqu'à sa fermeture ; s'il porte une suite
    /// ouverte, tout le reste du message est retenu (la question vient souvent après le tableau), puis rendu, corrigé, à la fin.
    /// </summary>
    public static partial class CalculAuTableau
    {
        [GeneratedRegex(@"(?<![\d,])(?<suite>\d{1,4}(?:\s*[,;]\s*\d{1,4}){2,})(?<fin>\s*[,;]?\s*(?:…|\.{2,}))")]
        private static partial Regex SuiteOuverteAuTableau();

        public sealed class SuiteSansReponseAuTableau
        {
            private const string Ouverture = "[ARDOISE]";
            private const string Fermeture = "[/ARDOISE]";

            private readonly StringBuilder _tenu = new();
            private readonly StringBuilder _passe = new();
            private bool _dansLeBloc;
            private bool _toutTenu;

            /// <summary>Nombre de suites coupées (journal).</summary>
            public int Coupes { get; private set; }

            public string Passer(string? fragment)
            {
                if (!string.IsNullOrEmpty(fragment)) _tenu.Append(fragment);
                if (_toutTenu) return string.Empty;

                var sortie = new StringBuilder();
                while (true)
                {
                    var texte = _tenu.ToString();
                    if (!_dansLeBloc)
                    {
                        var i = texte.IndexOf(Ouverture, StringComparison.OrdinalIgnoreCase);
                        if (i < 0)
                        {
                            // Un « [ARDO » en route reste retenu.
                            var garde = DebutPossible(texte);
                            Sortir(sortie, texte[..(texte.Length - garde)]);
                            _tenu.Remove(0, texte.Length - garde);
                            break;
                        }

                        Sortir(sortie, texte[..i]);
                        _tenu.Remove(0, i);
                        _dansLeBloc = true;
                        continue;
                    }

                    var f = texte.IndexOf(Fermeture, StringComparison.OrdinalIgnoreCase);
                    if (f < 0) break;
                    var bloc = texte[..(f + Fermeture.Length)];
                    if (SuiteOuverteAuTableau().IsMatch(bloc))
                    {
                        _toutTenu = true;
                        break;
                    }

                    Sortir(sortie, bloc);
                    _tenu.Remove(0, bloc.Length);
                    _dansLeBloc = false;
                }
                return sortie.ToString();
            }

            public string Terminer()
            {
                var texte = _tenu.ToString();
                _tenu.Clear();
                return _toutTenu ? Corriger(_passe + texte, _passe.Length) : texte;
            }

            private void Sortir(StringBuilder sortie, string texte)
            {
                sortie.Append(texte);
                _passe.Append(texte);
            }

            private static int DebutPossible(string texte)
            {
                for (var n = Math.Min(Ouverture.Length - 1, texte.Length); n > 0; n--)
                {
                    if (Ouverture.StartsWith(texte[^n..], StringComparison.OrdinalIgnoreCase)) return n;
                }
                return 0;
            }

            /// <summary>Le message entier ; seule la partie à partir de <paramref name="depuis"/> (non encore sortie) est rendue.</summary>
            private string Corriger(string message, int depuis)
            {
                var tenu = message[depuis..];
                var horsTableau = Regex.Replace(message, @"\[ARDOISE\].*?\[/ARDOISE\]", "\n", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (Suites(horsTableau) is not { Count: > 0 } questions) return tenu;

                var montantes = questions.Where(q => q.Pas > 0 && q.Enonce.StartsWith("quel nombre vient juste après", StringComparison.Ordinal)).ToList();
                if (montantes.Count == 0) return tenu;

                return Regex.Replace(tenu, @"\[ARDOISE\].*?\[/ARDOISE\]", bloc => SuiteOuverteAuTableau().Replace(bloc.Value, m =>
                {
                    var nombres = Regex.Matches(m.Groups["suite"].Value, @"\d+").ToList();
                    var valeurs = nombres.Select(n => int.Parse(n.Value, CultureInfo.InvariantCulture)).ToList();
                    foreach (var q in montantes)
                    {
                        var k = valeurs.IndexOf(q.Attendu);
                        if (k < 1 || valeurs[k - 1] != q.Attendu - q.Pas) continue;
                        if (valeurs.Zip(valeurs.Skip(1)).Any(p => p.Second - p.First != q.Pas)) continue;

                        Coupes++;
                        var avant = m.Groups["suite"].Value[..(nombres[k - 1].Index + nombres[k - 1].Length)];
                        var points = Regex.Match(m.Groups["fin"].Value, @"…|\.{2,}").Value;
                        var separateur = Regex.Match(m.Groups["suite"].Value, @"\s*[,;]\s*").Value;
                        return avant + separateur + points;
                    }
                    return m.Value;
                }), RegexOptions.IgnoreCase | RegexOptions.Singleline);
            }
        }
    }
}
