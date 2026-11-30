using SchoolWebApp.Api.Builders.impl;
using Xunit;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// SIGNALEMENT #115 (30/11/2026) — la fin de forfait ne décompte le reste que
    /// s'il correspond au tour en cours. Une coupure arrivée trop tôt (minuteur du
    /// navigateur débordé : 990 870 min restantes sur un compte « offert à vie »)
    /// est refusée.
    /// </summary>
    public class Signalement115FinForfaitTests
    {
        [Theory]
        // Coupure à l'échéance : il reste à peu près le tour en cours.
        [InlineData(0, 0, true)]
        [InlineData(45, 40, true)]
        [InlineData(120, 0, true)]
        [InlineData(180, 60, true)]
        // Le cas réel : 59 452 200 s restantes, tour en cours de quelques secondes.
        [InlineData(59_452_200, 5, false)]
        [InlineData(59_452_200, 0, false)]
        // Juste au-delà de la marge.
        [InlineData(121, 0, false)]
        [InlineData(15 * 60, 30, false)]
        public void FinForfaitCoherente(int restant, int enCours, bool attendu)
            => Assert.Equal(attendu, ChatViewModelBuilder.FinForfaitCoherente(restant, enCours));

        [Fact]
        public void TourEnCoursNegatifNeDonnePasDeMarge()
            => Assert.False(ChatViewModelBuilder.FinForfaitCoherente(500, -1000));
    }
}
