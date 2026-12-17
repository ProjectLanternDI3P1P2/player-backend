# Configuration des communications — Player

Référence : [architecture des communications](architecture/ARCHITECTURE_DES_COMMUNICATIONS_MICROSERVICES.fr.md), ADR-GLOB-002, 006, 008 et 009.

Cette configuration décrit la cible, même lorsque les adaptateurs sont absents.
Les futures implémentations devront lire ces sections via la configuration .NET.
Ajouter une clé ne crée pas le client, le consommateur ou l'instrumentation.
Le Compose de `frontend-game` fournit les valeurs de déploiement.

## gRPC sortant

| Variable | Adresse Compose |
| --- | --- |
| `Grpc__Dungeon__Address` | `http://dungeon:8081` |

Chaque dépendance possède `Grpc__<Service>__TimeoutSeconds` (5 secondes par défaut).
Les futurs clients doivent aussi lire :
- `Grpc__Resilience__Retry__MaxAttempts=1` : pas de retry automatique par défaut.
- `Grpc__Resilience__CircuitBreaker__FailureThreshold=5`.
- `Grpc__Resilience__CircuitBreaker__BreakDurationSeconds=30`.

Ces clés/seuils sont une convention locale, pas des valeurs imposées par les ADR.
Tout retry exige une opération rejouable et la conservation du `CommandId`.

### Démarrage et abandon d’une session

Player utilise les propriétés `RequestedByPlayerId` et `CreatorPlayerId`
de `CreateDungeonRunRequest`, disponibles depuis `Dungeon.Contracts` 10.0.0.
La première contient l’UUID du joueur authentifié, la seconde celui du créateur
de la session enregistré en base. Le client SignalR ne choisit aucun des deux.
Dungeon refuse un démarrage si l’un des identifiants manque ou s’ils diffèrent.

Player utilise désormais `Dungeon.Contracts` 11.0.0, publié depuis le tag
`contracts-v11.0.0`. Déployer d’abord Dungeon avec `AbandonDungeonRun`, puis
Player avec `PlayerIdentityService.ResolvePlayerId`. Une fois `Player.Contracts`
8.0.0 publié et le service Player à jour, Dungeon peut utiliser ce RPC pour
vérifier l’accès au groupe de joueurs lors de `JoinDungeon`.

## RabbitMQ

Paramètres communs : `RabbitMq__Enabled`, `RabbitMq__HostName`,
`RabbitMq__Port`, `RabbitMq__VirtualHost`, `RabbitMq__UserName`,
`RabbitMq__Password`, `RabbitMq__ExchangeName`.
Exchange de ce service : `player.events`.

Les consommateurs actifs quand `RabbitMq__Enabled=true` acquittent chaque livraison
après validation du message et commit de la transaction PostgreSQL.

| File par défaut | Option | Exchange | Routing key |
| --- | --- | --- | --- |
| `player.dungeon-run-ended` | `RabbitMq__DungeonRunEndedQueueName` | `dungeon.events` | `dungeon.dungeon-run-ended.v1` |
| `player.level-up` | `RabbitMq__LevelUpQueueName` | `progression.events` | `progression.level-up.v1` |

Player déclare la file de fin de run et sa liaison. GitOps provisionne la file de
passage de niveau et son binding avant le démarrage du producteur Progression.
Player a besoin du droit de lecture sur cette file.

## Progression par héros

Appliquer la migration `HeroDungeonProgression` avant de déployer Player.
Le serveur Dungeon doit prendre en charge le champ `dungeon_level` pour jouer
au niveau calculé par Player.

- Le niveau personnel `hero.dungeon_level` commence à 1. Les champs historiques de
  New Game Plus du compte et de la file de matchmaking restent inchangés. Le
  démarrage contrôle les héros actifs du groupe, refuse un écart supérieur à deux
  et transmet le maximum au service Dungeon. En cas de rejeu, la réponse gRPC
  indique le niveau déjà fixé. Une ancienne réponse sans niveau vaut 1.
- Le niveau joué et l'issue sont conservés sur `game_session`. Chaque membre du
  groupe initial a une ligne `game_session_member` unique par run et héros avec
  `dungeon_level_at_start` et `dungeon_level_after`. La clôture et la progression
  sont atomiques. Seuls les survivants du quatrième boss signalés par Dungeon
  encore présents à l'instant de la victoire gagnent un niveau de donjon.
  Les anciennes sessions sans niveau figé se ferment sans rattrapage.
- Le champ `dungeonLevel` est disponible dans la liste des héros, leur fiche et
  les événements de session. Sur la session, il indique le niveau du run.
  Sur chaque héros, il indique son niveau personnel de donjon.
- Le niveau de combat `hero.level` augmente sur réception d'un événement
  `progression.level-up.v1` validé pour le héros et son propriétaire. Les rediffusions
  et les niveaux inférieurs sont sans effet. Le prochain snapshot Combat et le
  profil lisent cette valeur. Le déblocage de compétences reste séparé.
- `GET /internal/game-sessions/{sessionId}/runs/{runId}/departures` renvoie un objet
  JSON associant chaque identifiant de héros parti à son instant de départ UTC.
  Un départ antérieur à la fin de la session reste visible après suppression du
  héros. La libération collective à la clôture est exclue. La réponse est `{}`
  en l'absence de départ et HTTP 404 si le couple session/run est inconnu.
  Cet endpoint interne permet à Progression de vérifier la présence à la fin
  de chaque combat, y compris en cas de livraison tardive.

## Autres paramètres fournis par Compose

- `ConnectionStrings__DefaultConnection` : uniquement la base de ce service.
- `Kestrel__Endpoints__Http__Url=http://+:8080`, `Protocols=Http1`.
- `Kestrel__Endpoints__Grpc__Url=http://+:8081`, `Protocols=Http2`.
- `Kestrel__Endpoints__Metrics__Url=http://+:8082`, `Protocols=Http1` : port de
  management. `/metrics` (Prometheus) n'est servi que sur ce port, via
  `RequireHost("*:8082")` (filtre sur l'en-tête Host, ADR 0038). Cible de scrape :
  `player:8082/metrics`, jamais via l'ingress.
- `StuckSessions__InactivityThresholdMinutes` (240, soit 4 h) et
  `StuckSessions__MetricRefreshSeconds` (60) : sessions bloquées (US-PLAYER-18),
  valeurs > 0 validées au démarrage. Voir le [runbook](runbooks/stuck-sessions.md).
- `Cors__AllowedOrigins__0` et `__1` : origines des deux fronts locaux.
- `Serilog__MinimumLevel__Default` : niveau de logs.
- `OTEL_SERVICE_NAME=player`.
- Variables standard réservées à l'instrumentation OpenTelemetry :
  `OTEL_RESOURCE_ATTRIBUTES`, `OTEL_SDK_DISABLED`, `OTEL_EXPORTER_OTLP_ENDPOINT`,
  `OTEL_EXPORTER_OTLP_PROTOCOL`, `OTEL_TRACES_EXPORTER`, `OTEL_METRICS_EXPORTER`,
  `OTEL_LOGS_EXPORTER`, `OTEL_TRACES_SAMPLER`.
  Le SDK est intégré pour les **métriques** uniquement : meter `Player`, exporteur
  Prometheus, sans OTLP. Les traces ne sont pas instrumentées. Aucun collecteur
  n'est installé. Le Compose de `frontend-game` fixe `OTEL_SDK_DISABLED=true` :
  vérifier si `/metrics` reste alimenté dans cette stack, sinon y passer la
  variable à `false` pour le service `player`.

Keycloak est validé à la gateway (ADR-GLOB-004), pas dans ce service :
aucune variable de validation JWT ou de client secret n'est injectée ici.

## Image et contrats privés

Le Dockerfile expose 8080, 8081 et 8082 en interne ; le Compose de `frontend-game` ne les publie pas sur l'hôte (le `compose.yaml` local les lie à 127.0.0.1).
`NuGet.config` réserve les packages de contrats à GitHub Packages.
Les identifiants passent par le secret BuildKit `github_packages_credentials`,
injecté dans `NuGetPackageSourceCredentials_github`, au format
`Username=<login>;Password=<token>;ValidAuthenticationTypes=Basic`.
Ne pas mettre de jeton dans un ARG, une image ou un fichier versionné.

```sh
docker build --secret id=github_packages_credentials,env=GITHUB_PACKAGES_CREDENTIALS .
```
