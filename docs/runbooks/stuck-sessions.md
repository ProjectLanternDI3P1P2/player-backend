# Runbook : sessions bloquées (US-PLAYER-18)

Alertes concernées : `PlayerStuckSessions`, `PlayerStuckSessionsMetricAbsent`.

Une session est **bloquée** quand :
- elle est en `Pending` ou `Active` (une session `Paused` est exclue : une pause est une inactivité normale) ;
- `ended_at` est nul ;
- sa dernière activité (`last_active_at`, sinon `started_at`) est plus ancienne que `StuckSessions:InactivityThresholdMinutes` (240 min, soit 4 h, par défaut). Une session sans aucune de ces deux dates est aussi considérée bloquée.

Les sessions en `Lobby` ne sont pas concernées.

**Attention aux runs longs.** Player ne reçoit aucun signal de vie pendant un run : `last_active_at` ne bouge qu'aux changements de statut. Un run légitime plus long que le seuil apparaît donc comme bloqué. C'est pourquoi le seuil par défaut est de 4 h, et pourquoi l'étape « Diagnostic » vérifie toujours le run côté Dungeon avant toute réparation.

Tant qu'une session bloquée n'est pas réparée, ses héros restent verrouillés : un héros ne peut appartenir qu'à une seule session active.

## 1. Symptôme

- **`PlayerStuckSessions`** : `max(player_sessions_stuck) > 0` pendant 15 min.
- **`PlayerStuckSessionsMetricAbsent`** : la jauge n'est plus publiée. Le worker ne parvient plus à compter, par exemple parce que la base est injoignable ; le log Warning « Refreshing the stuck game session metric failed » le confirme. La jauge peut aussi manquer parce que Prometheus ne scrape plus le port 8082 de Player.

## 2. Diagnostic

Prérequis : un compte qui a le rôle de realm Keycloak **`player-ops`**. Aucun autre rôle n'est accepté (403).

```bash
curl -H "Authorization: Bearer $OPS_TOKEN" \
  https://<gateway>/api/player/v1/ops/stuck-sessions
```

La réponse contient :
- `totalCount` : compté par une requête distincte de la liste, il peut différer de quelques sessions ;
- la liste, plafonnée à 500 sessions et triée de la plus ancienne activité à la plus récente. Pour chaque session : `sessionId`, `status`, `mode`, `creatorPlayerId`, `dungeonRunId`, `startedAt`, `lastActiveAt`, `inactiveForSeconds`, `blockedHeroIds`.

Ensuite :
1. **Dungeon** : le run (`dungeonRunId`) existe-t-il encore et progresse-t-il ? Consulter les logs de Dungeon.
2. **RabbitMQ** : l'événement `dungeon.dungeon-run-ended.v1` a-t-il été publié ? Vérifier la DLQ `player.events.v1.dead` et les logs du `DungeonRunEndedConsumer` de Player.
3. **Panne en cours** : si Dungeon ou RabbitMQ est en panne, corriger d'abord la panne. Les sessions se fermeront normalement quand les événements seront consommés.

## 3. Décision

Ne réparer que si le run Dungeon est **terminé, perdu ou irrécupérable**, et que son événement de fin ne pourra plus arriver.

Réparer une session dont le run tourne encore coupe la partie des joueurs côté Player : un événement de fin qui arriverait ensuite serait ignoré, car la session est déjà terminale.

## 4. Réparation

```bash
curl -X POST -H "Authorization: Bearer $OPS_TOKEN" -H "Content-Type: application/json" \
  -d '{"reason":"INC-42 dungeon outage, run lost"}' \
  https://<gateway>/api/player/v1/ops/sessions/<sessionId>/repair
```

Règles pour `reason` :
- obligatoire, 84 caractères maximum ;
- donner une **référence d'incident**, pas un récit. Les détails vont dans le ticket ;
- **aucune donnée personnelle** (pseudo, e-mail…) : la raison est écrite dans les logs et en base.

Effet, dans une seule transaction :
- la session passe en **`Failed`**, `ended_at` est renseigné et `termination_reason` vaut `OperatorRepair: <reason>` ;
- tous les membres encore présents passent en `Left`, ce qui libère les héros ;
- une ligne est ajoutée dans `game_session_transition` (`cause = OperatorRepair: <reason>`, `actor = operator:<X-User-Id>`) ;
- un log Warning d'audit est écrit, avec `SessionId`, `OperatorUserId`, `Reason` et `PreviousStatus` ;
- le compteur `player_sessions_repaired_total` est incrémenté.

Réponses possibles :

| Code | Signification |
| --- | --- |
| 200 | Session réparée. La réponse contient le snapshot, l'ancien statut, l'auteur et la date. |
| 401 | Identité absente. |
| 403 | Rôle `player-ops` absent. |
| 404 | Session inconnue. |
| 409 | Session pas (ou plus) bloquée : déjà terminale, en lobby, en pause (`Paused`), ou activité récente. |
| 422 | `reason` absente, vide ou trop longue. |

Les joueurs connectés ne sont pas notifiés en direct (pas de SignalR) : ils voient le nouvel état au prochain chargement.

## 5. Vérification

```sql
SELECT status, ended_at, termination_reason FROM game_session WHERE id = '<sessionId>';
SELECT source_status, target_status, cause, actor, occurred_at
  FROM game_session_transition WHERE session_id = '<sessionId>' ORDER BY occurred_at;
```

La jauge `player_sessions_stuck` redescend au prochain rafraîchissement, au plus tard après `StuckSessions:MetricRefreshSeconds` (60 s par défaut).

## Interdit

- **Aucun `UPDATE` SQL manuel** sur `game_session` ou `game_session_member` : il ne laisse ni auteur ni raison, et contourne les règles de fermeture.
- **Ne pas donner `player-ops` à un compte joueur ou à un compte de service applicatif.**

## Exemple de règle d'alerte

À déployer dans la plateforme (`platform-gitops`) avec le scrape de `player:8082/metrics`.

```yaml
apiVersion: monitoring.coreos.com/v1
kind: PrometheusRule
metadata:
  name: player-stuck-sessions
spec:
  groups:
    - name: player.sessions
      rules:
        - alert: PlayerStuckSessions
          # Every replica publishes the same global count: max(), never sum().
          expr: max(player_sessions_stuck) > 0
          for: 15m
          labels:
            severity: warning
          annotations:
            summary: "{{ $value }} Player game sessions are stuck"
            runbook_url: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/main/docs/runbooks/stuck-sessions.md
        - alert: PlayerStuckSessionsMetricAbsent
          expr: absent(player_sessions_stuck)
          for: 15m
          labels:
            severity: warning
          annotations:
            summary: "Player no longer publishes the stuck session metric"
            runbook_url: https://github.com/ProjectLanternDI3P1P2/player-backend/blob/main/docs/runbooks/stuck-sessions.md
```
