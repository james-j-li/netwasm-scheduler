using Scheduling.Timeline;

namespace Scheduling.Locales;

// Français (fr): its own class, so that an app that uses only some languages carries only theirs.
internal static class FrenchWords
{
    internal static readonly TimelineLocale Value = TimelineLocales.Make("fr", "Français",
        "dimanche|lundi|mardi|mercredi|jeudi|vendredi|samedi", "dim.|lun.|mar.|mer.|jeu.|ven.|sam.",
        "janvier|février|mars|avril|mai|juin|juillet|août|septembre|octobre|novembre|décembre", "janv.|févr.|mars|avr.|mai|juin|juil.|août|sept.|oct.|nov.|déc.",
        DayOfWeek.Monday, true,
        """
        Ressource
        {0} ligne|{0} lignes
        {0} sur {1} ligne|{0} sur {1} lignes
        Semaine du {0}
        S
        T
        Maintenant
        Début {0}
        Fin {0}
        {0} h de travail
        Jalon
        {0} % fait
        Échéance
        dépassée de
        non respectée
        Se répète : {0}
        Calendrier propre : {0}
        priorité {0}
        Faites glisser pour régler l’avancement
        {0} h
        {0} min
        {0} jour|{0} jours
        Pas avant {0}
        Fixer au {0}
        Début {0}, même fin
        Fin {0}
        Partie {0} commence {1}
        Nouvel événement · {0}
        Faites glisser vers un autre événement pour qu’il attende celui-ci (moitié gauche : son début ; moitié droite : sa fin)
        Faites glisser vers un autre événement pour le lier au début de celui-ci
        Nouveau nom
        Créerait une boucle
        Déjà lié
        Depuis le début : déposez sur la moitié début ou fin d’un événement
        Depuis la fin : déposez sur la moitié début ou fin d’un événement
        fin à début
        début à début
        fin à fin
        début à fin
        Période visible : Gauche et Droite pour se déplacer, Maj pour aller plus loin, + et - pour zoomer
        attend {0}, {1} l’attendent
        Avec {0} autre ressource
        Avec {0} autres ressources
        piloté par l’effort
        Piloté par l’effort
        en {0} parties
        marges
        Fixé
        Rompt le lien avec « {0} » de {1}
        Sur le chemin critique
        Marge {0}
        Chevauche un autre événement sur cette ressource
        Début au plus tôt le
        Début au plus tard le
        Fin au plus tôt le
        Fin au plus tard le
        Doit commencer le
        Doit finir le
        Le plus tard possible
        Le plus tôt possible
        planning des ressources
        Planning des ressources. Cliquez sur un événement, puis les flèches le déplacent, Maj plus loin, + et - changent son travail, virgule et point son avancement, [ et ] vont à ses voisins, L puis Entrée le lie à un autre, F2 le renomme, Suppr le supprime. Ctrl+clic ou Maj+glisser en sélectionne plusieurs ; Ctrl+C, Ctrl+X et Ctrl+V copient, coupent et collent. Glissez sur un espace vide pour ajouter un événement, Alt+clic pour un jalon.
        Planning des ressources, en lecture seule. Cliquez sur un événement pour le sélectionner ; [ et ] vont à ses voisins, Entrée l’amène à l’écran.
        Ressources
        Faites glisser pour redimensionner la grille
        Faites glisser pour redimensionner la colonne
        Trier par {0}
        Replier la grille sur sa première colonne
        Afficher toutes les colonnes de la grille
        Heures réservées
        Événements
        Vue d’ensemble
        {0} de ses événements en chevauchent un autre
        Jusqu’à {0} événements se chevauchent ici ; ils sont empilés sur {0} pistes
        {0} h réservées sur {1} h disponibles à l’écran
        Histogramme (H)
        Temps réservé face à la capacité sous cette ligne (H)
        Replier
        Déplier
        Replier {0}
        Déplier {0}
        {0}, groupe
        (aucun)
        pauses
        {0} jours par semaine
        « {0} » ne peut plus respecter sa règle ({1}) : ce qu’il attend le repousse.
        Retirer la contrainte
        « {0} » perd sa règle de date et va là où ses liens le placent.
        Le fixer à sa date
        « {0} » reste le {1} ; le lien qui le pousse est rompu, en pointillés.
        « {0} » est fixé, donc « {1} », qui attend « {2} », est rompu de {3} h de travail.
        Supprimer le lien
        « {0} » n’attend plus « {1} ».
        « {0} » chevauche maintenant {1} sur {2}.
        un autre événement
        « {0} »
        Niveler {0}
        Ce qui se chevauche sur {0} est retardé jusqu’à ce que plus rien ne se chevauche.
        Annuler
        La modification est annulée ; rien d’autre ne change.
        Annulé : {0}
        Lien « {0} → {1} » supprimé et « {1} → {2} » créé
        Si « {0} » attendait « {1} », cela fermerait une boucle : {2}.
        Supprimer « {0} → {1} »
        Ce lien disparaît : « {1} » n’attend plus « {0} », et « {2} » attend « {1} ».
        Aucun lien n’est créé.
        Pas lié : cela aurait fermé une boucle.
        Règles de « {0} » modifiées
        « {0} » peut aller partout
        « {0} » doit rester {1}
        « {0} » est verrouillé
        « {0} » ne peut pas bouger dans le temps
        « {0} » reste sur {1}
        le travail de « {0} » est fixe
        le début de « {0} » est fixe
        « {0} » chevaucherait « {1} »
        après {0}
        avant {0}
        sur {0}
         ou {0}
        dans ses heures de travail
        Le planning est en lecture seule : rien ne peut être modifié.
        Non autorisé : {0}.
        {0} : 1 événement modifié. Moteur {1} ms, rendu {2} ms.
        {0} : {3} événements modifiés. Moteur {1} ms, rendu {2} ms.
        Faites glisser une barre pour la déplacer (haut et bas changent la ressource), ses bords pour changer son début ou son travail, un espace vide pour ajouter un événement.
        Balayez pour défiler. Touchez une barre pour ses poignées, maintenez-la pour la déplacer ; maintenez un espace vide pour ajouter un événement.
        « {0} » ne peut pas s’attendre lui-même.
        « {0} » attend déjà « {1} ».
        Pas lié : si « {0} » attendait « {1} », cela ferait une boucle ({2}).
        Lié ({0}) : « {1} » attend « {2} »{3}
        « {0} » attend « {1} », {2}
        sans décalage
        Lien supprimé : « {0} » n’attend plus « {1} » (Ctrl+Z remet le lien)
        Lien depuis « {0} » : allez à l’événement qui doit l’attendre ([ ] ou les flèches), puis Entrée. Échap annule.
        Lien depuis « {0} » : allez à l’événement qui doit l’attendre, puis Entrée.
        Entrée : « {0} » attendra « {1} » ; Échap annule.
        Allez d’abord à un autre événement : « {0} » ne peut pas s’attendre lui-même.
        Lien sélectionné ({0}) : « {1} » attend « {2} »{3}
        .
        . Suppr le supprime.
        . Suppr le supprime, Entrée le modifie.
        {0} événements sélectionnés. Faites-en glisser un ou utilisez les flèches pour tous les déplacer ; Suppr les supprime ; Ctrl+C les copie.
        « {0} » sélectionné.
        « {0} » sélectionné. Les flèches le déplacent, + et - changent son travail, [ et ] vont à ses voisins, F2 le renomme.
        Rien n’est sélectionné.
        Sélectionnez d’abord un événement : Ctrl+A sélectionne tous ceux de sa ressource.
        Le cadre n’a touché aucun événement.
        {0} événements déplacés
        {0} événements supprimés (Ctrl+Z les rétablit)
        Sélectionnez d’abord des événements à copier.
        « {0} » copié : Ctrl+V le colle sous le pointeur.
        {0} événements et {1} liens entre eux copiés : Ctrl+V les colle sous le pointeur.
        {0} événement coupé : Ctrl+V le colle sous le pointeur.
        {0} événements coupés : Ctrl+V les colle sous le pointeur.
        Rien à coller : Ctrl+C copie les événements sélectionnés.
        1 événement{0} collé sur {1} (un Ctrl+Z le retire)
        {2} événements{0} collés sur {1} (un Ctrl+Z les retire)
         et 1 lien
         et {0} liens
        « {0} » est fait à {1} %
        « {0} » modifié
        « {0} » est aussi sur {1}
        « {0} » n’est plus sur {1}
        « {0} » prend {1} % de {2}
        « {0} » : {1}
        « {0} » est piloté par l’effort
        « {0} » a une durée fixe
        « {0} » coupé le {1}
        « {0} » est de nouveau d’un seul tenant
        « {0} » : {1} h avant, {2} h après
        « {0} » a la priorité {1}
        Rien à niveler avec ces options
        Nivelé : {0} déplacés ; le projet finit {1} (au lieu de {2})
        , {0} coupés
        « {0} » est déjà sur {1}
        « {0} » déplacé sur {1}
        Deux parties de « {0} » réunies
        Partie {0} de « {1} » déplacée
        {0} ajouté
        {0} renommé en {1}
        {0} a {1} événement : déplacez-le d’abord, ou dites où il va.
        {0} a {1} événements : déplacez-les d’abord, ou dites où ils vont.
        {0} retiré
        Histogramme de {0} affiché (H sur sa ligne le masque).
        Histogramme de {0} masqué.
        Tous les histogrammes affichés.
        Tous les histogrammes masqués.
        Lignes dans leur propre ordre.
        Lignes triées par {0}, croissant.
        Lignes triées par {0}, décroissant.
        {0} replié : {1} lignes. Dernier repli {2} ms.
        {0} déplié : {1} lignes. Dernier dépli {2} ms.
        {0} replié. Dernier repli {1} ms.
        {0} déplié. Dernier dépli {1} ms.
        Sélection : touchez des événements pour les ajouter ou les retirer ; touchez un espace vide pour finir.
        Faites glisser « {0} » : il est fixé là où vous le déposez.
        Faites glisser « {0} » : tout l’événement bouge, chaque partie.
        L’hôte a arrêté ce déplacement.
        L’hôte a arrêté ce redimensionnement.
        {0} – {1} sélectionné sur {2}.
        Aujourd’hui ({0}) est hors de la plage valide.
        Aujourd’hui ({0}) est hors de ce planning.
        Aujourd’hui, {0}.
        Les heures sont affichées en {0}.
        Calendriers modifiés, replanifié
        « {0} » déplacé sur {1}
        « {0} » n’est plus fixé
        « {0} » fixé au {1} (Ctrl+Z l’annule)
        le calendrier de sa ressource
        son propre calendrier
        échéance {0}
        pas d’échéance
        « {0} » réglé à {1} h de travail
        « {0} » redimensionné à {1} h de travail
        « {0} » commence {1}, {2} h de travail
        Jalon « {0} » ajouté sur {1}, {2} (F2 le renomme)
        « {0} » ajouté sur {1}, {2}, {3} h (F2 le renomme)
        « {0} » supprimé (Ctrl+Z le rétablit)
        « {0} » renommé en « {1} »
        Renommer « {0} » : Entrée garde le nouveau nom, Échap le laisse.
        « {0} » trouvé sur {1}. Les flèches le déplacent, + et - changent son travail.
        Aucun nom d’événement ne contient « {0} ».
        Rien ne se chevauche : rien à niveler
        {0} événements en chevauchement nivelés en retardant {1} ; le projet finit {2} (au lieu de {3})
        « {0} » annulé
        « {0} » rétabli
        Aucun lien créé.
        « {0} » ne peut pas commencer plus tôt : il est au début du projet.
        « {0} » ne peut pas commencer plus tôt : il attend « {1} ».
        déplacer « {0} » sur {1}
        changer le travail de « {0} »
        déplacer le début de « {0} »
        ajouter un événement sur {0}
        supprimer « {0} »
        faire que « {0} » attende « {1} »
        supprimer le lien de « {0} » à « {1} »
        changer l’avancement de « {0} »
        renommer « {0} »
        Ajouter un jalon ici
        Coller ici
        Sélectionner plusieurs
        Renommer
        Modifier…
        Fixer là où je le dépose
        Ne plus fixer
        Déplacer tout l’événement
        Copier
        Couper
        Supprimer
        Événement
        Début
        Fin
        Travail (h)
        Fait (%)
        Planning
        Le planning en image
        Le planning en image, partie {0} sur {1}
        Nouvel événement
        Page {0} sur {1}
        Toute la journée
        +{0} autre|+{0} autres
        Semaine
        Jour
        Mois
        Semaine {0}
        Sem.
        {0} au {1}
        {0} {1}
        {0}
        Affichage : {0}
        « {0} » commence maintenant {1}
        « {0} » se termine maintenant {1}
        « {0} » se termine {1} : la fin a été placée à la fin de son temps de travail
        « {0} » dure maintenant toute la journée le {1}
        {0} est en dehors des dates qui peuvent être affichées
        Événements du {0}
        Fermer
        Aucun événement
        {0} événement|{0} événements
        calendrier
        Les flèches changent de jour et d’heure, Entrée ajoute ou ouvre, Page précédente et Page suivante reculent et avancent
        Liste
        Aujourd’hui
        Demain
        Jour {0} sur {1}
        Dès {0}
        Jusqu’à {0}
        Haut et bas passent d’un rendez-vous à l’autre, Entrée en ouvre un, Page préc. et Page suiv. reculent et avancent
        Année
        {0} : {1}, {2}
        Moins
        Plus
        Les flèches changent de jour, Entrée ouvre le jour, Page préc. et Page suiv. changent d’année
        {0} jour|{0} jours
        {0} semaine|{0} semaines
        Aucun événement ne correspond
        Un événement : {0}
        {0} événement|{0} événements
        Aucun temps libre de {0} ou plus
        Un créneau libre : {0}
        {0} créneau libre de {1} ou plus : {2}|{0} créneaux libres de {1} ou plus, le premier {2}
        {0} h réservées sur {1} h ({2} %)
        En surcharge : {0} (jusqu’à {1} jours)
        Personne n’est en surcharge
        Aucun conflit
        {0} conflit|{0} conflits
        « {0} » et « {1} » se chevauchent sur {2}
        « {0} » commence avant que « {1} » le permette, de {2}
        « {0} » finit {1}, après son échéance {2}
        « {0} » ne peut pas respecter sa règle de date : {1}
        « {0} » est hors des dates permises
        « {0} » est hors de sa zone permise
        {0} événement sur le chemin critique ; le projet finit {1}|{0} événements sur le chemin critique ; le projet finit {1}
        Aucun chemin critique
        Rien n’a changé
        {0} événement a changé|{0} événements ont changé
        ajouté
        supprimé
        déplacé depuis {0}
        finit maintenant {0} (avant {1})
        déplacé de {0} vers {1}
        renommé depuis « {0} »
        « {0} » va de {1} à {2}
        Il ne peut pas commencer avant {0}
        Sa règle de date : {0}
        Il est fixé au {0}
        Il attend « {0} » ({1})
        Il commence au début du projet
        Il attend des heures ouvrées dans le calendrier de {0} jusqu’à {1}
        Ses {0} de travail s’étalent sur {1} avec le temps libre entre
        Il peut glisser de {0} avant que la fin du projet ne bouge
        Il est sur le chemin critique : tout retard repousse la fin du projet
        Il retient {0}
        Il respecte son échéance {0}
        Il manque son échéance {0} de {1}
        Conflit : {0}
        {0} % fait
        pas commencé
        en cours
        terminé
        en retard
        à risque
        Déplacer « {0} » au {1}
        Confier « {0} » à {1}
        Faire durer « {0} » {1}
        Ajouter « {0} » pour {1} le {2}
        Supprimer « {0} »
        Niveler {0} événement|Niveler {0} événements
        Déplacer « {0} » dans le temps libre du {1}
        {0} autre événement bouge avec lui|{0} autres événements bougent avec lui
        résout {0} conflit|résout {0} conflits
        crée {0} nouveau conflit|crée {0} nouveaux conflits
        Impossible : {0}
        le planning est en lecture seule
        « {0} » est verrouillé
        « {0} » ne peut pas bouger dans le temps
        « {0} » reste sur {1}
        la durée de « {0} » est fixe
        l’application ne le permet pas
        ce serait hors des dates permises
        « {0} » serait hors de sa zone permise
        « {0} » ne peut pas chevaucher un autre événement
        Il n’y a pas d’événement {0}
        Il n’y a pas de ressource {0}
        Rien à niveler
        Rien à résoudre
        En attente de l’accord de la personne
        Accepté : {0}
        Refusé : {0}
        Il n’y a pas de proposition à accepter
        Proposé
        Mon planning
        À suivre
        Commence dans {0}
        Se termine dans {0}
        En cours
        Libre {0}
        Rien de prévu
        Plus rien aujourd’hui
        Rien ce jour-là
        Jour de repos
        Congé
        En attente de réponse
        Approuvé
        Refusé
        Commencer
        Terminé
        « {0} » commencé
        « {0} » terminé
        « {0} » fait à {1} %
        Note
        Note enregistrée pour « {0} »
        Enregistrer
        Annuler
        Fermer
        Demander un échange
        Échange demandé pour « {0} »
        Échange : {0}
        Compris
        Vu : « {0} »
        Nouveau
        Déplacé
        Avant : {0}
        Supprimé : « {0} »
        1 changement depuis votre dernière visite
        {0} changement depuis votre dernière visite|{0} changements depuis votre dernière visite
        Aucun changement depuis votre dernière visite
        Tout marquer comme vu
        Tous les changements vus
        Demander un congé
        Motif
        Envoyer
        Congé demandé : {0}
        {0} réservées
        Semaine précédente
        Semaine suivante
        Mois précédent
        Mois suivant
        Agenda
        3 jours
        Avancement
        Du
        Au
        « {0} » commence dans {1}
        Maintenant
        Avec {0}
        Passé
        {0} : {1}
        Aujourd’hui, la semaine et le mois. Balayez la bande de la semaine pour changer de semaine ; touchez un événement pour voir ce que vous pouvez faire.
        Non autorisé : « {0} »
        """, plurals: PluralRule.OneUpToTwo);
}
