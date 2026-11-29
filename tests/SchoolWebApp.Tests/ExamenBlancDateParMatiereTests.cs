using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Tests
{
    /// <summary>
    /// UNE DATE PAR MATIÈRE D'EXAMEN BLANC — Camara, le 28/11/2026 : « quand on ajoute plusieurs matières, pour chaque
    /// matière du bloc une date différente ». Un brevet blanc tient souvent sur deux jours (lundi 7 : maths, français ;
    /// mardi 8 : histoire-géo, sciences).
    /// </summary>
    public class ExamenBlancDateParMatiereTests
    {
        private static readonly DateTime Lundi7 = new(2026, 12, 7);
        private static readonly DateTime Mardi8 = new(2026, 12, 8);
        private static readonly TimeSpan Neuf = new(9, 0, 0);
        private static readonly TimeSpan Quatorze = new(14, 0, 0);

        [Fact]
        public void Le_jour_et_l_heure_de_l_examen_ne_se_recopient_pas_la_matiere_le_suit()
        {
            Assert.Equal((null, null), ExamensBlancs.DateDeLaMatiere(Lundi7, Neuf, Lundi7, Neuf));
            Assert.Equal((null, null), ExamensBlancs.DateDeLaMatiere(Lundi7.AddHours(10), null, Lundi7, null));
        }

        [Fact]
        public void Un_autre_jour_ou_une_autre_heure_devient_la_date_propre_de_la_matiere()
        {
            Assert.Equal((Mardi8, (TimeSpan?)Neuf), ExamensBlancs.DateDeLaMatiere(Mardi8, Neuf, Lundi7, Neuf));

            // Même jour, autre heure (maths le matin, français l'après-midi) : la matière garde son heure à elle.
            Assert.Equal((Lundi7, (TimeSpan?)Quatorze), ExamensBlancs.DateDeLaMatiere(Lundi7, Quatorze, Lundi7, Neuf));

            // Sans heure alors que l'examen en a une : c'est aussi une date propre, sans heure.
            Assert.Equal((Lundi7, (TimeSpan?)null), ExamensBlancs.DateDeLaMatiere(Lundi7, null, Lundi7, Neuf));
        }

        [Fact]
        public void L_examen_deplace_d_une_semaine_decale_d_autant_le_second_jour()
        {
            Assert.Equal(new DateTime(2026, 12, 15), ExamensBlancs.Decaler(Mardi8, Lundi7, new DateTime(2026, 12, 14)));
            Assert.Null(ExamensBlancs.Decaler(null, Lundi7, new DateTime(2026, 12, 14)));
        }

        [Fact]
        public void Premier_et_dernier_jour_viennent_des_matieres_et_l_effacement_suit_le_dernier()
        {
            var examen = new ExamenBlanc
            {
                DateExamen = Lundi7,
                Matieres =
                [
                    new ExamenBlancMatiere { MatiereLibelle = "Histoire-Géographie", DateEpreuve = Mardi8, DatePropre = true },
                    new ExamenBlancMatiere { MatiereLibelle = "Mathématiques", DateEpreuve = Lundi7 },
                ],
            };

            Assert.Equal(Lundi7, examen.PremierJour);
            Assert.Equal(Mardi8, examen.DernierJour);
            Assert.Equal(new DateTime(2027, 2, 8), ExamensBlancs.EffacementLe(examen.DernierJour));
        }

        [Fact]
        public void Un_examen_d_un_seul_jour_ou_sans_matiere_garde_sa_date()
        {
            var vide = new ExamenBlanc { DateExamen = Lundi7 };
            Assert.Equal(Lundi7, vide.PremierJour);
            Assert.Equal(Lundi7, vide.DernierJour);

            var unJour = new ExamenBlanc
            {
                DateExamen = Lundi7,
                Matieres = [new ExamenBlancMatiere { DateEpreuve = Lundi7 }, new ExamenBlancMatiere { DateEpreuve = Lundi7 }],
            };
            Assert.Equal(unJour.PremierJour, unJour.DernierJour);
        }
    }
}
