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
            // Min's sur le texte. La migration `AvisDemande1h` la crée d'abord en recopiant le modèle manuel « Demande d'avis :
            // 1 h offerte » (id 24 en ligne) ; ce texte de secours ne sert que s'il n'existe pas.
            modeles = [.. modeles, new ModeleMail
            {
                Code = CodeModeleMail.AvisDemande1h,
                Nom = "Avis : demande après 1 h de cours",
                Description = "Envoyé tout seul, une seule fois, au parent dont les enfants ont fait ensemble 1 heure de cours. "
                              + "Catégorie « Demandes d’avis » (lien de désinscription). Texte PROVISOIRE : à relire avant d’allumer.",
                Sujet = "Votre avis compte : 1 heure de cours offerte",
                Titre = "Votre avis compte",
                Texte = "Bonjour {{prenom}},\n\n"
                        + "Votre enfant a déjà passé 1 heure en cours avec son professeur Mimia. Merci de votre confiance !\n\n"
                        + "Pourriez-vous nous dire en quelques mots ce que vous en pensez ? Pour vous remercier, "
                        + "1 heure de cours est ajoutée tout de suite à votre forfait dès que votre avis est envoyé.\n\n"
                        + "[[Donner mon avis]]({{lienAvis}})\n\n"
                        + "À bientôt,\nL’équipe Mimia",
                Frequence = FrequenceEnvoi.Aucune,
                Actif = false,
            }];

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
