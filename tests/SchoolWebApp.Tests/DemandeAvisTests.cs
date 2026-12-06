using SchoolWebApp.Dal.Repositories;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>La fenêtre d'avis montrée d'elle-même au parent — Camara, le 06/12/2026.</summary>
    public class DemandeAvisTests
    {
        private static readonly DateTime Maintenant = new(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);

        [Fact]
        public void Jamais_demande_on_peut() =>
            Assert.True(DemandeAvisRepository.RythmePermet(0, null, false, Maintenant));

        [Theory]
        [InlineData(9, false)]
        [InlineData(10, true)]
        public void Dix_jours_entre_deux_demandes(int joursEcoules, bool attendu) =>
            Assert.Equal(attendu, DemandeAvisRepository.RythmePermet(1, Maintenant.AddDays(-joursEcoules), false, Maintenant));

        [Fact]
        public void Trois_fois_au_plus() =>
            Assert.False(DemandeAvisRepository.RythmePermet(3, Maintenant.AddDays(-60), false, Maintenant));

        [Fact]
        public void Ne_plus_me_demander_arrete_tout() =>
            Assert.False(DemandeAvisRepository.RythmePermet(0, null, true, Maintenant));
    }
}
