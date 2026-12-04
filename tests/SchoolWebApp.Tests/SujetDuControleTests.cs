using System.Reflection;
using SchoolWebApp.Api.Builders.impl;
using SchoolWebApp.Api.Services;
using SchoolWebApp.Domain.Models;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>Conversation 67 : le sujet tapé par l'élève (contrôle n° 64) fixe ce que le professeur travaille.</summary>
    public class SujetDuControleTests
    {
        private const string Sujet = "Les  verbes irréguliers ser tener estar et les verbes pronominaux";

        [Fact]
        public void Sujet_precis_et_programme_connu_la_consigne_cite_le_sujet()
        {
            var consigne = SujetDuControle.Consigne(Sujet, "Espagnol", perimetreConnu: true);

            Assert.Contains($"« {Sujet} »", consigne);
            Assert.Contains("ni dans ce sujet ni dans le programme déjà listé ici", consigne);
            Assert.Contains("n'écris que des notions de ce sujet ou de ce programme", consigne);
            Assert.DoesNotContain("ou de son programme", consigne);
            Assert.EndsWith(". ", consigne);
        }

        /// <summary>
        /// CORRIGER d'Ismail (04/12) : le programme connu contient PLUS que le sujet tapé. Les notions du programme
        /// restent listées, comptées dans [CONTROLE_PRET], et la consigne du sujet ne les exclut pas.
        /// </summary>
        [Fact]
        public void Programme_plus_large_que_le_sujet_les_notions_du_programme_restent_comptees()
        {
            var controle = new ControleScolaireEleve
            {
                Id = 64, MatiereLibelle = "Espagnol", DateControle = new DateTime(2026, 11, 30),
                Sujet = "Les verbes irréguliers ser tener estar",
            };
            var preparation = new PreparationControle
            {
                Pourcent = 20, PerimetreConnu = true, Total = 2,
                Notions = new List<NotionControle>
                {
                    new() { Id = 1, Libelle = "Le verbe tener au présent", EtatMesure = "fragile", Etat = "en-cours", Pourcent = 40 },
                    new() { Id = 2, Libelle = "Les verbes pronominaux", EtatMesure = "a-decouvrir", Etat = "a-decouvrir", Pourcent = 0 },
                },
            };
            var m = typeof(ChatViewModelBuilder).GetMethod("MarqueurControle", BindingFlags.NonPublic | BindingFlags.Static)!;
            var texte = (string)m.Invoke(null, new object?[] { controle, 1, preparation, new DateTime(2026, 11, 29, 18, 0, 0), 1, null })!;

            // La consigne du sujet est posée et laisse le programme listé dans le cadre.
            Assert.Contains("ni dans ce sujet ni dans le programme déjà listé ici", texte);
            // La notion du programme HORS sujet tapé reste listée et comptée pour le verdict.
            Assert.Contains("JAMAIS TRAVAILLÉES AVEC TOI (à enseigner, pas à réviser) : « Les verbes pronominaux »", texte);
            Assert.Contains("LE PROGRAMME COMPLET, À COUVRIR EN ENTIER DANS TON OBSERVATION :", texte);
            Assert.Contains("- Les verbes pronominaux : jamais travaillée avec toi (0 %)", texte);
            Assert.Contains("- Le verbe tener au présent :", texte);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("  ")]
        [InlineData("Contrôle d'espagnol")]
        public void Sujet_absent_ou_vague_rien(string? sujet)
        {
            Assert.Equal(string.Empty, SujetDuControle.Consigne(sujet, "Espagnol", perimetreConnu: true));
        }

        [Fact]
        public void Programme_inconnu_rien()
        {
            Assert.Equal(string.Empty, SujetDuControle.Consigne(Sujet, "Espagnol", perimetreConnu: false));
        }
    }
}
