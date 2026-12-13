using Microsoft.EntityFrameworkCore;
using SchoolWebApp.Dal.Entities;
using SchoolWebApp.Domain.Models;

namespace SchoolWebApp.Dal.Seed
{
    /// <summary>
    /// Les six courriels automatiques du menu « Automatique » — Camara, le
    /// 15/09/2026.
    ///
    /// NE RÉÉCRIT JAMAIS UNE LIGNE EXISTANTE : le nom, la description, le texte
    /// et la programmation appartiennent à l'administration dès que la ligne
    /// existe. Un semis qui les rétablirait au démarrage effacerait chaque
    /// correction faite depuis l'écran.
    ///
    /// NE RECRÉE PAS CE QU'ON A SUPPRIMÉ. Relance et Rappels, sans règle
    /// d'envoi, se suppriment depuis l'écran : ils ne sont semés qu'à la toute
    /// première fois, quand aucun courriel automatique n'existe encore. Les
    /// quatre courriels reliés à un envoi (bilans, fin d'essai, demandes d'avis)
    /// ne se suppriment pas, et sont rétablis s'ils manquent : sans eux, le code
    /// d'envoi n'aurait plus de texte à envoyer.
    ///
    /// TOUS ÉTEINTS, SAUF LES BILANS. Un courriel qui écrit à des parents ne
    /// doit partir que parce qu'un administrateur l'a relu et programmé. Les
    /// bilans partent déjà chaque semaine : les semer éteints les arrêterait
    /// au premier déploiement.
    ///
    /// LES VARIABLES `{{prenom}}`, `{{lienAvis}}`… sont remplacées pour chaque
    /// parent au moment de l'envoi. L'écran en affiche la liste à côté du
    /// message.
    /// </summary>
    public static class ModelesMailSeeder
    {
        public static async Task SeedAsync(SchoolWebAppDatabaseContext context, CancellationToken ct = default)
        {
            var maintenant = DateTime.UtcNow;

            var modeles = new[]
            {
                new ModeleMail
                {
                    Code = CodeModeleMail.Bilans,
                    Nom = "Bilans aux parents",
                    Description = "Chaque semaine, le bilan de chaque enfant : ce qu’il a travaillé, ses progrès "
                                  + "et ce qui reste fragile. Les destinataires ne changent pas : les parents "
                                  + "d’un enfant ayant une formule payante.",
                    Sujet = "Le bilan de {{prenomEnfant}} — {{dateDebut}}",
                    Titre = string.Empty,
                    Texte = string.Empty,
                    Frequence = FrequenceEnvoi.Semaine,
                    JourSemaine = 1,
                    HeureEnvoi = new TimeOnly(9, 0),
                    Actif = true,
                },
                new ModeleMail
                {
                    Code = CodeModeleMail.Relance,
                    Nom = "Relance",
                    Description = "Relancer les parents. Les règles restent à définir — plusieurs types de "
                                  + "relance sont prévus : rien n’est envoyé pour l’instant.",
                    Frequence = FrequenceEnvoi.Aucune,
                },
                new ModeleMail
                {
                    Code = CodeModeleMail.Rappels,
                    Nom = "Rappels",
                    Description = "Des rappels aux parents, sans doute sous forme de messages individuels. "
                                  + "Rien n’est envoyé pour l’instant.",
                    Frequence = FrequenceEnvoi.Aucune,
                },
                new ModeleMail
                {
                    Code = CodeModeleMail.FinEssai,
                    Nom = "Période d’essai",
                    Description = "La veille de la fin de sa période d’essai, prévient le parent et l’invite à "
                                  + "choisir une formule pour que son enfant garde son professeur.",
                    Sujet = "Votre période d’essai Mimia se termine demain",
                    Titre = "Votre essai se termine demain",
                    Texte = "Bonjour {{prenom}},\n\n"
                            + "Votre période d’essai Mimia se termine le **{{dateFinEssai}}**.\n\n"
                            + "Pour que votre enfant garde son professeur — et tout ce qu’il a déjà appris "
                            + "sur lui —, choisissez la formule qui vous convient : {{lienTarifs}}\n\n"
                            + "À bientôt,\nL’équipe Mimia",
                    Frequence = FrequenceEnvoi.Jour,
                    HeureEnvoi = new TimeOnly(10, 0),
                },
                new ModeleMail
                {
                    Code = CodeModeleMail.AvisEssai,
                    Nom = "Demande d’avis période d’essai",
                    Description = "Trois jours après son inscription, demande au parent comment se passe sa "
                                  + "découverte de Mimia, et l’invite à laisser son avis.",
                    Sujet = "Comment se passent vos premiers jours sur Mimia ?",
                    Titre = "Votre avis compte",
                    Texte = "Bonjour {{prenom}},\n\n"
                            + "Vous avez rejoint Mimia il y a quelques jours. Comment se passent les "
                            + "premières séances de votre enfant ?\n\n"
                            + "Votre retour nous aide à améliorer le professeur : ce qui fonctionne, ce qui "
                            + "manque, ce qui vous a surpris. Quelques mots suffisent : {{lienAvis}}\n\n"
                            + "Merci,\nL’équipe Mimia",
                    Frequence = FrequenceEnvoi.Jour,
                    HeureEnvoi = new TimeOnly(11, 0),
                },
                new ModeleMail
                {
                    Code = CodeModeleMail.AvisGeneral,
                    Nom = "Demande d’avis général",
                    Description = "Demande aux parents abonnés qui n’ont pas encore laissé d’avis ce qu’ils "
                                  + "pensent du site et de leur expérience, et s’ils ont des suggestions "
                                  + "d’amélioration. Au plus une fois tous les trois mois par parent.",
                    Sujet = "Votre avis sur Mimia, et vos idées pour l’améliorer",
                    Titre = "Qu’en pensez-vous ?",
                    Texte = "Bonjour {{prenom}},\n\n"
                            + "Votre enfant travaille avec Mimia depuis quelque temps. Qu’en pensez-vous : "
                            + "le site, les séances, le suivi que vous recevez ?\n\n"
                            + "Et si une chose pouvait être améliorée, laquelle ? Toutes les suggestions "
                            + "sont lues : {{lienAvis}}\n\n"
                            + "Merci pour votre aide,\nL’équipe Mimia",
                    Frequence = FrequenceEnvoi.Semaine,
                    JourSemaine = 4,
                    HeureEnvoi = new TimeOnly(11, 0),
                },
            };

            // LE PRÉLÈVEMENT REFUSÉ (Camara, 04/12/2026) : le texte du courriel qui partait déjà, devenu modifiable.
            // ALLUMÉ, contrairement aux autres : il partait déjà à chaque premier refus, l'éteindre au déploiement
            // laisserait des parents sans nouvelles d'un impayé. Pas de programmation : il part sur l'événement.
            modeles = [.. modeles, new ModeleMail
            {
                Code = CodeModeleMail.PrelevementRefuse,
                Nom = "Paiement refusé",
                Description = "Envoyé tout seul au parent abonné dès qu’un prélèvement est refusé (une fois par "
                              + "impayé), avec le bouton pour régler. Vous êtes aussi prévenu sur Telegram.",
                Sujet = "Votre prélèvement n’a pas pu être effectué",
                Titre = "Votre paiement n’est pas passé",
                Texte = "Bonjour {{prenom}},\n\n"
                        + "Le prélèvement de **{{montant}}** pour votre formule {{formule}} n’a pas pu être effectué "
                        + "le {{dateRefus}}. Pas d’inquiétude, cela arrive souvent et se règle en deux minutes.\n\n"
                        + "{{situation}}\n\n"
                        + "{{prochaineTentative}}\n\n"
                        + "[[Régler maintenant]]({{lienReglement}})\n\n"
                        + "[[Mettre ma carte à jour]]({{lienForfait}})\n\n"
                        + "Votre numéro de carte est saisi chez notre prestataire de paiement, Stripe : Mimia ne le "
                        + "voit jamais.\n\n"
                        + "Une question ? Écrivez-nous à support@mimia.fr.\n\n"
                        + "À bientôt,\nL’équipe Mimia",
                Frequence = FrequenceEnvoi.Aucune,
                Actif = true,
            }];

            // LE PARRAINAGE RÉCOMPENSÉ (Camara, 05/12/2026) : au parrain, dès que son filleul a payé son premier mois.
            // ALLUMÉ : le parrainage ne s'ouvre que quand l'administration règle ses pourcentages, et un parrain doit
            // savoir pourquoi sa facture baisse.
            modeles = [.. modeles, new ModeleMail
            {
                Code = CodeModeleMail.ParrainageRecompense,
                Nom = "Parrainage récompensé",
                Description = "Envoyé tout seul au parrain dès qu’un parent qui a utilisé son code a payé son premier "
                              + "mois. Vous êtes aussi prévenu sur Telegram.",
                Sujet = "Votre parrainage vous rapporte {{reduction}} de réduction",
                Titre = "Merci pour votre parrainage !",
                Texte = "Bonjour {{prenom}},\n\n"
                        + "Bonne nouvelle : un parent a utilisé votre code de parrainage et vient de s’abonner à Mimia.\n\n"
                        + "Vous gagnez **{{reduction}}** de réduction, appliquée {{quandReduction}}. Avec vos "
                        + "parrainages en attente, votre réduction totale est de **{{reductionTotale}}**.\n\n"
                        + "Les réductions s’additionnent : chaque parent qui s’abonne avec votre code "
                        + "**{{codeParrainage}}** vous en rapporte une nouvelle.\n\n"
                        + "[[Voir mes parrainages]]({{lienParrainage}})\n\n"
                        + "Merci de faire connaître Mimia,\nL’équipe Mimia",
                Frequence = FrequenceEnvoi.Aucune,
                Actif = true,
            }];

            // LA FIN D'ESSAI QUAND LE TEMPS EST ÉPUISÉ (Min's, 05/12/2026, 4622 ; textes de Slimane) : dès qu'il reste 3 minutes
            // ou moins au temps d'essai. ÉTEINT au déploiement : rien ne part tant que Min's n'a pas validé l'aperçu et allumé
            // l'interrupteur. Le bloc du code ESSAI10 s'ajoute par le code (parent qui a accepté les offres), avant « À bientôt ».
            modeles = [.. modeles, new ModeleMail
            {
                Code = CodeModeleMail.EssaiTempsEpuise,
                Nom = "Fin d’essai : temps épuisé",
                Description = "Envoyé tout seul au parent en essai dès qu’il reste 3 minutes ou moins à son temps d’essai "
                              + "(une seule fois), avec le code ESSAI10 mis en valeur s’il a accepté les offres.",
                // v2 (Ismail) : un sujet propre à ce courriel — « Votre essai s’est-il bien passé ? » est déjà celui du mail 14.
                Sujet = "Votre essai Mimia est terminé",
                Titre = "Votre essai Mimia est terminé",
                Texte = "Bonjour {{prenom}},\n\n"
                        + "Le temps d’essai offert est maintenant écoulé. Merci d’avoir fait découvrir Mimia à votre enfant !\n\n"
                        + "S’il souhaite continuer, il garde le même professeur, qui se souvient de tout ce qu’ils ont vu "
                        + "ensemble. Il reprendra exactement là où il s’est arrêté, à son rythme.\n\n"
                        + "[[Voir les formules]]({{lienTarifs}})\n\n"
                        + "Une question ? Envoyez-nous un message à {{lienSupport}}.\n\n"
                        + "À bientôt,\nL’équipe Mimia",
                Frequence = FrequenceEnvoi.Aucune,
                Actif = false,
            }];

            // L'HEURE OFFERTE POUR UN AVIS (Min's, 07/12/2026, 5256) : au parent qui écrit son PREMIER avis, juste après le
            // crédit automatique de 60 minutes. ALLUMÉ : c'est la demande de Min's (« en les prévenant par mail »).
            // Courriel de service, HTML complet (voir `ModeleAvisCadeau`).
            modeles = [.. modeles, new ModeleMail
            {
                Code = CodeModeleMail.AvisCadeau,
                Nom = "Avis : 1 h cadeau",
                Description = "Envoyé tout seul au parent qui écrit son tout premier avis, juste après l’ajout automatique "
                              + "d’1 heure offerte à son forfait (une seule fois par parent).",
                Sujet = ModeleAvisCadeau.Sujet,
                Titre = ModeleAvisCadeau.Titre,
                Texte = ModeleAvisCadeau.Html.Replace("\r\n", "\n"),
                Frequence = FrequenceEnvoi.Aucune,
                Actif = true,
            }];

            // LA DEMANDE D'AVIS APRÈS 1 H DE COURS (Min's, 08/12/2026, 5445/5447) : ÉTEINTE, allumée seulement après le « oui » de
            // Min's sur le texte. La migration `AvisDemande1h` la crée d'abord avec le texte validé (`mail.html`) ; le semis met
            // EXACTEMENT le même texte s'il manque (aucun texte de secours non validé).
            modeles = [.. modeles, new ModeleMail
            {
                Code = CodeModeleMail.AvisDemande1h,
                Nom = "Avis : demande après 1 h de cours",
                Description = "Envoyé tout seul, une seule fois, au parent dont les enfants ont fait ensemble 1 heure de cours. "
                              + "Catégorie « Demandes d’avis » (lien de désinscription). Texte validé par Min's (mail.html du 08/12/2026).",
                Sujet = ModeleAvisDemande1h.Sujet,
                Titre = ModeleAvisDemande1h.Titre,
                Texte = ModeleAvisDemande1h.Texte,
                Frequence = FrequenceEnvoi.Aucune,
                Actif = false,
            }];

            // LE 1ER COURS DE L'ESSAI (Min's, 12/12/2026, oui 6820) : compte rendu (avec / sans rapport) et rappel à l'heure
            // choisie. ÉTEINTS, TEXTES PROVISOIRES clairement marqués : les vrais textes viendront de Slimane et Réda, puis le
            // oui de Min's sur l'aperçu allumera chaque modèle depuis Admin › Mails › Automatique.
            modeles = [.. modeles,
                new ModeleMail
                {
                    Code = CodeModeleMail.CompteRenduPremierCours,
                    Nom = "Essai : compte rendu du 1er cours (avec rapport)",
                    Description = "[TEXTE PROVISOIRE — à remplacer par le texte de Slimane / Réda avant d’allumer] "
                                  + "1 h après le 1er cours, s’il reste des minutes d’essai : ce que l’enfant a travaillé, "
                                  + "ce qu’il reste à revoir, les minutes restantes.",
                    Sujet = "[PROVISOIRE] Le 1er cours de {{prenomEnfant}} sur Mimia : ce qu’il a travaillé",
                    Titre = "Le 1er cours de {{prenomEnfant}}",
                    Texte = "[TEXTE PROVISOIRE — NE PAS ALLUMER]\n\n"
                            + "Bonjour {{prenom}},\n\n"
                            + "Voici ce que {{prenomEnfant}} a travaillé pendant son 1er cours ({{matiere}}) :\n\n"
                            + "- Travaillé : {{travaille}}\n"
                            + "- À revoir : {{aRevoir}}\n\n"
                            + "Il lui reste **{{minutesRestantes}} minutes** offertes pour aller plus loin. "
                            + "Une idée pour le 2e cours : préparer son prochain contrôle, ou revoir ce point avec son professeur.\n\n"
                            + "{{lienCours}}",
                    Frequence = FrequenceEnvoi.Aucune,
                    Actif = false,
                },
                new ModeleMail
                {
                    Code = CodeModeleMail.CompteRenduPremierCoursSansRapport,
                    Nom = "Essai : compte rendu du 1er cours (sans rapport)",
                    Description = "[TEXTE PROVISOIRE — à remplacer par le texte de Slimane / Réda avant d’allumer] "
                                  + "1 h après un 1er cours trop court pour un rapport : les minutes restantes et une idée de 2e cours. "
                                  + "Aucune phrase sur ce qui a été travaillé.",
                    Sujet = "[PROVISOIRE] Il reste {{minutesRestantes}} minutes à {{prenomEnfant}} avec son professeur",
                    Titre = "Son 1er cours a commencé",
                    Texte = "[TEXTE PROVISOIRE — NE PAS ALLUMER]\n\n"
                            + "Bonjour {{prenom}},\n\n"
                            + "Le 1er cours de {{prenomEnfant}} a commencé : il lui reste **{{minutesRestantes}} minutes** offertes.\n\n"
                            + "Une idée pour en profiter : préparer son prochain contrôle avec son professeur. "
                            + "Il lui suffit de dire la date et le chapitre.\n\n"
                            + "{{lienCours}}",
                    Frequence = FrequenceEnvoi.Aucune,
                    Actif = false,
                },
                new ModeleMail
                {
                    Code = CodeModeleMail.RappelPremierCours,
                    Nom = "Essai : rappel du 1er cours à l’heure choisie",
                    Description = "[TEXTE PROVISOIRE — à remplacer par le texte de Slimane / Réda avant d’allumer] "
                                  + "À l’heure choisie par le parent sur « Vos enfants » (8 h – 21 h), annulé si un cours a commencé.",
                    Sujet = "[PROVISOIRE] C’est l’heure du 1er cours de {{prenomEnfant}}",
                    Titre = "C’est l’heure du 1er cours",
                    Texte = "[TEXTE PROVISOIRE — NE PAS ALLUMER]\n\n"
                            + "Bonjour {{prenom}},\n\n"
                            + "Vous aviez choisi {{heure}} pour le 1er cours de {{prenomEnfant}} : son professeur l’attend.\n\n"
                            + "{{lienCours}}",
                    Frequence = FrequenceEnvoi.Aucune,
                    Actif = false,
                },
            ];

            // L'ACCUEIL DU NOUVEAU PARENT (Min's, 13/12/2026, oui 7231) : remplace le « Bienvenue sur Mimia » codé en dur de
            // l'identité. ÉTEINTS, TEXTES PROVISOIRES : le HTML de Slimane (accueil-sans-enfant.html / accueil-avec-enfant.html)
            // sera collé depuis Admin › Mails › Automatique, puis allumé.
            modeles = [.. modeles,
                new ModeleMail
                {
                    Code = CodeModeleMail.BienvenueSansEnfant,
                    Nom = "Accueil : nouveau parent sans enfant",
                    Description = "[TEXTE PROVISOIRE — à remplacer par le HTML de Slimane avant d’allumer] "
                                  + "~10 min après l’inscription, au parent qui n’a encore ajouté aucun enfant (relu juste avant l’envoi).",
                    Sujet = "[PROVISOIRE] Bienvenue sur Mimia : il ne reste qu’à ajouter votre enfant",
                    Titre = "Bienvenue sur Mimia",
                    Texte = "[TEXTE PROVISOIRE — NE PAS ALLUMER]\n\n"
                            + "Bonjour {{prenom}},\n\n"
                            + "Votre compte est ouvert. Ajoutez le profil de votre enfant : son 1er cours l’attend.\n\n"
                            + "{{lienEnfant}}",
                    Frequence = FrequenceEnvoi.Aucune,
                    Actif = false,
                },
                new ModeleMail
                {
                    Code = CodeModeleMail.BienvenueAvecEnfant,
                    Nom = "Accueil : nouveau parent avec enfant",
                    Description = "[TEXTE PROVISOIRE — à remplacer par le HTML de Slimane avant d’allumer] "
                                  + "~10 min après l’inscription, au parent qui a déjà ajouté au moins un enfant (relu juste avant l’envoi).",
                    Sujet = "[PROVISOIRE] Bienvenue sur Mimia : le 1er cours de votre enfant l’attend",
                    Titre = "Bienvenue sur Mimia",
                    Texte = "[TEXTE PROVISOIRE — NE PAS ALLUMER]\n\n"
                            + "Bonjour {{prenom}},\n\n"
                            + "Votre compte est ouvert et le profil de votre enfant est prêt : son professeur l’attend.\n\n"
                            + "{{lienCours}}",
                    Frequence = FrequenceEnvoi.Aucune,
                    Actif = false,
                },
            ];

            var dejaSemes = await context.ModelesMail
                .AnyAsync(m => m.Nature == NatureModeleMail.Automatique, ct);

            var existants = await context.ModelesMail
                .Where(m => m.Code != null)
                .Select(m => m.Code!)
                .ToListAsync(ct);

            var ajoutes = 0;

            foreach (var modele in modeles)
            {
                if (existants.Contains(modele.Code!)) continue;

                // Absent alors que le menu a déjà été semé : un administrateur l'a
                // supprimé. On respecte ce choix, sauf pour un courriel dont le
                // code d'envoi a besoin.
                if (dejaSemes && !CodeModeleMail.EstRelieAUnEnvoi(modele.Code)) continue;

                modele.Nature = NatureModeleMail.Automatique;
                modele.DateCreation = maintenant;
                context.ModelesMail.Add(modele);
                ajoutes++;
            }

            if (ajoutes > 0) await context.SaveChangesAsync(ct);
        }
    }
}
