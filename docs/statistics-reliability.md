# Fiabilité des événements Player

Le producteur utilise les messages générés des projets Leaderboard.Contracts, Dungeon.Contracts et Reward.Contracts. Les fichiers de contrat appartiennent à leurs dépôts respectifs. Les dépendances sont épinglées à la préversion du lot E pour que les environnements local et CI compilent le même programme.

La classe du héros est identifiée par son code métier. Les événements P08, P11 et P15 sont des variantes du champ Protobuf 41. Le niveau initial et P10 utilisent les champs officiels du message. Le contrôle du contrat s’exécute avant l’ajout dans l’outbox. Les identifiants de fait existants sont conservés pour les réessais.

Appliquer la migration PersistRankAvailability avant le redémarrage de Player. Sur les inscriptions antérieures, la disponibilité du rang reste inconnue. Les nouvelles entrées conservent le percentile de rapprochement et l’indicateur de disponibilité du classement. Un percentile de 100 peut être le dernier rang réel ou la valeur de repli utilisée pour former un groupe.

La réponse Reward de vérification du propriétaire comporte l’identifiant du joueur uniquement pour le propriétaire actif. Un compte supprimé ou un autre compte reçoit une réponse vide.

Mettre à jour Leaderboard avant les producteurs. Le consommateur garde la lecture des corps archivés. Une reprise des niveaux produit une observation de référence et ne doit pas créer d’activité de jeu.
