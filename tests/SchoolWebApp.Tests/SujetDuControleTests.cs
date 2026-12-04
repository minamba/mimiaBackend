using SchoolWebApp.Api.Services;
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
            Assert.Contains("[CONTROLE_NOTIONS] que des notions de ce sujet", consigne);
            Assert.EndsWith(". ", consigne);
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
