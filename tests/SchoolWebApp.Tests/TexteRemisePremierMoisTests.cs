using System.Net;
using SchoolWebApp.Api.Services.Notifications;
using SchoolWebApp.Api.Services.Paiement;
using SchoolWebApp.Domain.Emails;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// TEXTE DE LA REMISE (Min's, 05/12/2026, Telegram 4631) : sous le ticket du bloc code promo, « 10 % de réduction sur
    /// le premier mois » (et non plus « 10 % sur une seule facture »). Les autres durées gardent leur fin de phrase.
    /// Fonctions pures : aucune base, aucun envoi.
    /// </summary>
    public class TexteRemisePremierMoisTests
    {
        private static readonly DateTime Maintenant = new(2026, 12, 5, 10, 0, 0, DateTimeKind.Utc);

        private static Dictionary<string, ValeurVariable> Variables(
            string code, int pourcent, string duree, int? mois = null, DateTime? expire = null)
        {
            var lu = new CodePromoInfo
            {
                Id = 1, Code = code, Actif = true, Pourcentage = pourcent, Duree = duree, DureeMois = mois, ExpireLe = expire,
                Portee = PorteeCodePromo.Tous, Formules = [],
            };
            var (v, refus) = CodePromoMail.Variables(code, lu, Maintenant);
            Assert.Null(refus);
            return Assert.IsType<Dictionary<string, ValeurVariable>>(v);
        }

        private static string Bloc(string type, Dictionary<string, ValeurVariable> v) =>
            WebUtility.HtmlDecode(BlocCodePromo.Composer(type, v, "https://mimia.fr")).Replace(' ', ' ');

        [Theory]
        [InlineData(DureeCodePromo.UneFois, null, "10 % de réduction sur le premier mois</p>")]
        [InlineData(DureeCodePromo.PlusieursMois, 3, "10 % de réduction pendant 3 mois</p>")]
        [InlineData(DureeCodePromo.Toujours, null, "10 % de réduction tant que l’abonnement dure</p>")]
        public void Ligne_sous_le_ticket_par_duree(string duree, int? mois, string attendu)
        {
            var html = Bloc(CodeModeleMail.EssaiTempsEpuise, Variables("ESSAI10", 10, duree, mois));

            Assert.Contains(attendu, html);
            Assert.DoesNotContain("seule facture", html);
            Assert.DoesNotContain("de réduction de réduction", html);
        }

        [Fact]
        public void Avec_date_de_fin_la_validite_suit_inchangee()
        {
            var fin = new DateTime(2026, 12, 31, 22, 59, 59, DateTimeKind.Utc);
            var html = Bloc(CodeModeleMail.FinEssai, Variables("ESSAI10", 10, DureeCodePromo.UneFois, expire: fin));

            Assert.Contains("10 % de réduction sur le premier mois · valable jusqu’au 31 décembre 2026 inclus</p>", html);
        }

        /// <summary>Toutes les phrases du bloc, pour chaque type de mail : jamais de reste « seule facture », jamais doublé.</summary>
        [Fact]
        public void Aucune_phrase_bancale_dans_les_textes_par_type()
        {
            var v = Variables("ESSAI10", 10, DureeCodePromo.UneFois);
            foreach (var type in BlocCodePromo.ParType.Keys)
            {
                var html = Bloc(type, v);
                Assert.DoesNotContain("seule facture", html);
                Assert.DoesNotContain("réduction de réduction", html);
                Assert.DoesNotContain("de réduction sur le premier mois sur", html);
                Assert.Contains("10 % de réduction sur le premier mois</p>", html);
            }
        }

        [Fact]
        public void Exemple_de_l_apercu_sans_code()
        {
            Assert.Equal("sur le premier mois", CodePromoMail.Exemples()["duree_remise"].Texte);
        }

        /// <summary>Rendu HTML réel du bloc ESSAI10 pour la capture à 390 px (seulement si MIMIA_TEST_RENDU est posé).</summary>
        [Fact]
        public void Rendu_du_bloc_ESSAI10_pour_capture()
        {
            var dossier = Environment.GetEnvironmentVariable("MIMIA_TEST_RENDU");
            if (string.IsNullOrEmpty(dossier)) return;
            Directory.CreateDirectory(dossier);
            foreach (var (nom, type) in new[] { ("temps-epuise", CodeModeleMail.EssaiTempsEpuise), ("fin-essai", CodeModeleMail.FinEssai) })
            {
                foreach (var (suffixe, expire) in new[] { ("sans-date", (DateTime?)null), ("avec-date", new DateTime(2026, 12, 31, 22, 59, 59, DateTimeKind.Utc)) })
                {
                    var bloc = BlocCodePromo.Composer(type, Variables("ESSAI10", 10, DureeCodePromo.UneFois, expire: expire), "https://mimia.fr");
                    File.WriteAllText(Path.Combine(dossier, $"bloc-essai10-{nom}-{suffixe}.html"),
                        "<!doctype html><html><head><meta charset=\"utf-8\"></head><body style=\"margin:0;background:#f4f4f7\">"
                        + bloc + "</body></html>");
                }
            }
        }
    }
}
