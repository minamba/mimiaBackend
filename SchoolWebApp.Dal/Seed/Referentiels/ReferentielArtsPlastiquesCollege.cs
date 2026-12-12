namespace SchoolWebApp.Dal.Seed.Referentiels
{
    /// <summary>
    /// Les arts plastiques du COLLÈGE (6e, 5e, 4e, 3e), professeure Jeanne — ouverts le 12/12/2026 (Min's :
    /// « on ouvre au collège seulement pour l'instant »). Le lycée reste dans ReferentielArtsVisuels.
    /// </summary>
    public static class ReferentielArtsPlastiquesCollege
    {
        // PROVENANCE : BO n° 31 du 30/07/2020 (programmes consolidés des cycles 3 et 4), confirmé pour 2026-2027
        // par les pages Éduscol « Enseigner au cycle 3 / 4 ». Analyse détaillée, sources et URL :
        // revues/2026-12-12-programme-arts-plastiques/ (tâche 2115). Le texte ne répartit pas les compétences par
        // année : la place de chaque ligne dans sa classe est une PROPOSITION. Libellés repris en substance du BO,
        // parfois resserrés, jamais élargis. 3e : une ligne pour l'oral de soutenance du brevet (histoire des arts,
        // parcours d'éducation artistique et culturelle), seule place des arts plastiques à l'examen.
        //
        // SEMÉES DANS LE MÊME APPEL QUE LE LYCÉE (ReferentielSeeder) : un second appel désactiverait l'autre moitié.
        public static readonly (string Niveau, string Code, string Domaine, string Libelle, int Ordre)[] Competences =
        {
            // SIXIEME
            ("SIXIEME", "ARTS_6E_EPC_NUMERIQUE", "Expérimenter, produire, créer", "Utiliser les outils informatiques de l'image et de la recherche d'information au service de sa pratique", 1),
            ("SIXIEME", "ARTS_6E_PROJ_SPECTATEUR", "Mettre en œuvre un projet artistique", "Adapter son projet aux contraintes de réalisation et à la prise en compte du spectateur", 2),
            ("SIXIEME", "ARTS_6E_PROJ_ANTICIPER", "Mettre en œuvre un projet artistique", "Anticiper les difficultés éventuelles d'une production plastique", 3),
            ("SIXIEME", "ARTS_6E_EXPR_ARTISTES", "S'exprimer, analyser, s'ouvrir à l'altérité", "Établir une relation entre sa pratique, celle de ses pairs et celle des artistes", 4),
            ("SIXIEME", "ARTS_6E_REP_SITUER", "Se repérer dans les domaines liés aux arts plastiques", "Situer une œuvre dans une aire géographique ou culturelle et dans un temps historique", 5),
            ("SIXIEME", "ARTS_6E_REPR_PRESENTER", "Représentation plastique et dispositifs de présentation", "La mise en regard et en espace : cadre, socle, piédestal, vitrine, musée, in situ", 6),
            ("SIXIEME", "ARTS_6E_REPR_RECEPTION", "Représentation plastique et dispositifs de présentation", "La prise en compte du spectateur : accrochage, mise en scène, frontalité, parcours", 7),
            ("SIXIEME", "ARTS_6E_FAB_ESPACE", "Fabrications, relation entre l'objet et l'espace", "Espace de l'œuvre et espace du spectateur : vide et plein, intérieur et extérieur, passage", 8),
            ("SIXIEME", "ARTS_6E_FAB_ARCHI", "Fabrications, relation entre l'objet et l'espace", "Les volumes dans l'espace et l'architecture : équilibre, déséquilibre", 9),
            ("SIXIEME", "ARTS_6E_MAT_REALITE", "Matérialité de la production, constituants de l'œuvre", "La réalité concrète d'une œuvre : le rôle de la matérialité dans les effets sensibles", 10),
            ("SIXIEME", "ARTS_6E_MAT_ENJEUX", "Matérialité de la production, constituants de l'œuvre", "Les enjeux des matériaux : réemploi, matériaux transformés, dégradables ou non", 11),
            ("SIXIEME", "ARTS_6E_MAT_QUANTITE", "Matérialité de la production, constituants de l'œuvre", "Quantité et qualité de la couleur : formats, surfaces, teintes, intensité, nuances, lumière", 12),

            // CINQUIEME
            ("CINQUIEME", "ARTS_5E_EPC_LANGAGES", "Expérimenter, produire, créer", "Choisir, mobiliser et adapter des moyens plastiques variés selon leurs effets dans une intention", 1),
            ("CINQUIEME", "ARTS_5E_EPC_REFLEXIF", "Expérimenter, produire, créer", "S'approprier des questions artistiques en s'appuyant sur une pratique réflexive", 2),
            ("CINQUIEME", "ARTS_5E_PROJ_CONCEVOIR", "Mettre en œuvre un projet artistique", "Concevoir, réaliser et donner à voir des projets artistiques individuels ou collectifs", 3),
            ("CINQUIEME", "ARTS_5E_EXPR_DIRE", "S'exprimer, analyser, s'ouvrir à l'altérité", "Dire avec un vocabulaire approprié ce que l'on fait, ressent, imagine, observe, analyse", 4),
            ("CINQUIEME", "ARTS_5E_EXPR_LIENS", "S'exprimer, analyser, s'ouvrir à l'altérité", "Établir des liens entre son travail, les œuvres rencontrées et les démarches observées", 5),
            ("CINQUIEME", "ARTS_5E_REP_RECONNAITRE", "Se repérer dans les domaines liés aux arts plastiques", "Reconnaître des œuvres de domaines et d'époques variés et en saisir le sens et l'intérêt", 6),
            ("CINQUIEME", "ARTS_5E_REPR_RESSEMBLANCE", "La représentation ; images, réalité et fiction", "La ressemblance : rapport au réel, écart expressif, ressemblance et vraisemblance", 7),
            ("CINQUIEME", "ARTS_5E_REPR_DISPOSITIF", "La représentation ; images, réalité et fiction", "Le dispositif de représentation : espace littéral et suggéré, organisation et composition", 8),
            ("CINQUIEME", "ARTS_5E_MAT_TRANSFORMER", "La matérialité de l'œuvre ; l'objet et l'œuvre", "La transformation de la matière : relations entre matières, outils et gestes", 9),
            ("CINQUIEME", "ARTS_5E_MAT_QUALITES", "La matérialité de l'œuvre ; l'objet et l'œuvre", "Les qualités physiques des matériaux et leur sens dans une intention ; fini et non fini", 10),
            ("CINQUIEME", "ARTS_5E_ESP_CORPS", "L'œuvre, l'espace, l'auteur, le spectateur", "La relation du corps à la production : geste, trace, performance, œuvre éphémère", 11),
            ("CINQUIEME", "ARTS_5E_HDA_OEUVRE", "Histoire des arts", "Analyser une œuvre d'une thématique d'histoire des arts travaillée dans l'année", 12),

            // QUATRIEME
            ("QUATRIEME", "ARTS_4E_EPC_NUMERIQUE", "Expérimenter, produire, créer", "Recourir à des outils numériques de captation et de réalisation à des fins de création", 1),
            ("QUATRIEME", "ARTS_4E_EPC_DOCUMENTER", "Expérimenter, produire, créer", "Exploiter des informations et une documentation, notamment iconique, au service d'un projet", 2),
            ("QUATRIEME", "ARTS_4E_PROJ_ETAPES", "Mettre en œuvre un projet artistique", "Se repérer dans les étapes d'une production plastique et en anticiper les difficultés", 3),
            ("QUATRIEME", "ARTS_4E_PROJ_AUTONOMIE", "Mettre en œuvre un projet artistique", "Faire preuve d'autonomie, d'initiative et d'esprit critique dans un projet artistique", 4),
            ("QUATRIEME", "ARTS_4E_EXPR_AVIS", "S'exprimer, analyser, s'ouvrir à l'altérité", "Expliciter sa pratique, écouter et accepter des avis divers et contradictoires", 5),
            ("QUATRIEME", "ARTS_4E_REP_CARACTERISER", "Se repérer dans les domaines liés aux arts plastiques", "Identifier ce qui situe une œuvre : caractéristiques plastiques, culturelles, symboliques", 6),
            ("QUATRIEME", "ARTS_4E_REPR_NARRATION", "La représentation ; images, réalité et fiction", "La narration visuelle : mouvement, temporalité, séquence, cadrage, montage, ellipse", 7),
            ("QUATRIEME", "ARTS_4E_REPR_STATUT_IMAGE", "La représentation ; images, réalité et fiction", "Statut et sens des images : expression artistique ou communication visuelle ; œuvre ou image d'œuvre", 8),
            ("QUATRIEME", "ARTS_4E_MAT_COULEUR", "La matérialité de l'œuvre ; l'objet et l'œuvre", "La matérialité et la qualité de la couleur : sensation colorée et matière colorée", 9),
            ("QUATRIEME", "ARTS_4E_MAT_OBJET", "La matérialité de l'œuvre ; l'objet et l'œuvre", "L'objet comme matériau en art : détournement, citation, décontextualisation", 10),
            ("QUATRIEME", "ARTS_4E_ESP_PRESENCE", "L'œuvre, l'espace, l'auteur, le spectateur", "La présence matérielle de l'œuvre dans l'espace : échelle, in situ, dispositifs de présentation", 11),
            ("QUATRIEME", "ARTS_4E_HDA_OEUVRE", "Histoire des arts", "Analyser une œuvre d'une thématique d'histoire des arts travaillée dans l'année", 12),

            // TROISIEME
            ("TROISIEME", "ARTS_3E_EPC_HYBRIDER", "Expérimenter, produire, créer", "Explorer les champs de la pratique plastique et leurs hybridations, notamment numériques", 1),
            ("TROISIEME", "ARTS_3E_EPC_RECEPTION", "Expérimenter, produire, créer", "Penser la réception de sa production dès la création, y compris sa présentation numérique", 2),
            ("TROISIEME", "ARTS_3E_PROJ_REORIENTER", "Mettre en œuvre un projet artistique", "Confronter intention et réalisation pour adapter et réorienter un projet", 3),
            ("TROISIEME", "ARTS_3E_EXPR_SOUTENIR", "S'exprimer, analyser, s'ouvrir à l'altérité", "S'exprimer pour soutenir des intentions artistiques ou une interprétation d'œuvre", 4),
            ("TROISIEME", "ARTS_3E_EXPR_REGARD", "S'exprimer, analyser, s'ouvrir à l'altérité", "Porter un regard avisé sur les images fixes et animées, analogiques et numériques", 5),
            ("TROISIEME", "ARTS_3E_REP_INTERPRETER", "Se repérer dans les domaines liés aux arts plastiques", "Proposer et soutenir l'analyse et l'interprétation d'une œuvre", 6),
            ("TROISIEME", "ARTS_3E_REP_DEBAT", "Se repérer dans les domaines liés aux arts plastiques", "Situer une démarche du point de vue de l'auteur et du spectateur ; prendre part au débat sur l'art", 7),
            ("TROISIEME", "ARTS_3E_REPR_AUTONOMIE", "La représentation ; images, réalité et fiction", "L'autonomie de l'œuvre : art abstrait, informel, concret ; mise en abyme", 8),
            ("TROISIEME", "ARTS_3E_REPR_NUMERIQUE", "La représentation ; images, réalité et fiction", "Concevoir, produire et diffuser des images à l'ère du numérique", 9),
            ("TROISIEME", "ARTS_3E_MAT_STATUT_OBJET", "La matérialité de l'œuvre ; l'objet et l'œuvre", "Les statuts de l'objet en art : objet non artistique, objet d'art, objet d'étude", 10),
            ("TROISIEME", "ARTS_3E_MAT_NUMERIQUE", "La matérialité de l'œuvre ; l'objet et l'œuvre", "Le numérique comme processus et matériau artistique ; regard critique sur son coût énergétique", 11),
            ("TROISIEME", "ARTS_3E_ESP_EXPERIENCE", "L'œuvre, l'espace, l'auteur, le spectateur", "L'expérience sensible de l'espace de l'œuvre : point de vue de l'auteur et du spectateur", 12),
            ("TROISIEME", "ARTS_3E_ESP_METISSAGES", "L'œuvre, l'espace, l'auteur, le spectateur", "Les métissages entre arts plastiques, sciences et technologies numériques", 13),
            ("TROISIEME", "ARTS_3E_DNB_ORAL", "Brevet — oral de soutenance", "Préparer l'oral du brevet sur un objet d'histoire des arts ou un projet (EPI, parcours artistique)", 14),
        };
    }
}
