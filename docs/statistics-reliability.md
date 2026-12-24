# Fiabilité des événements Player

Le producteur utilise les messages générés des projets Leaderboard.Contracts, Dungeon.Contracts et Reward.Contracts. Les fichiers de contrat appartiennent à leurs dépôts respectifs. Les dépendances sont épinglées à la préversion du lot E pour que les environnements local et CI compilent le même programme.

La classe du héros est identifiée par son code métier `class_code`. Les événements P08, P11 et P15 utilisent le champ Protobuf 41, `typed_context`. Le consommateur garde la lecture du champ 39 pour les archives. Le niveau initial et P10 utilisent les champs officiels du message. Le contrôle du contrat s’exécute avant l’ajout dans l’outbox. Les identifiants de fait existants sont conservés pour les réessais.

Appliquer la migration `PersistRankAvailability` avant le redémarrage de Player. Un percentile de 100 peut correspondre à la dernière place réelle (`rank_known=true`) ou à un héros sans classement disponible (`rank_known=false`). L’absence du champ sur les inscriptions antérieures laisse la disponibilité du rang inconnue.

Une suppression de compte annule la seule recherche encore en attente. La transaction publie la décision P11 habituelle et efface les tickets. Le message conserve les identifiants de jeu historiques sans nom, pseudonyme ni motif de suppression.

La réponse Reward de vérification du propriétaire comporte l’identifiant du joueur uniquement pour le propriétaire actif. Un compte supprimé ou un autre compte reçoit une réponse vide.

Mettre à jour Leaderboard avant les producteurs. La reprise des niveaux produit une observation de référence à la date d’import. Elle ne constitue aucune activité de jeu et ne permet pas de reconstituer les victoires antérieures.
