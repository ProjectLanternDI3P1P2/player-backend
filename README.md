# Player Backend

Deployment parameters and target service communications are documented in
[deployment configuration](docs/deployment-configuration.md).

The Player microservice: a .NET 10 Clean Architecture solution, its CI pipeline,
and its release flow.

Vocabulary is defined in [CONTEXT.md](./CONTEXT.md). Shared technical choices are
recorded in [BACKEND_TECHNICAL_DECISIONS.md](./BACKEND_TECHNICAL_DECISIONS.md),
and the decisions behind this repository's own shape in [docs/adr](./docs/adr).

## Structure

```text
Player.Domain/          entities, enums, domain services, repository interfaces
Player.Application/     commands, queries, handlers, validators, pipeline behaviours
Player.Infrastructure/  EF Core, repository implementations, external services
Player.Presentation/    HTTP API: controllers, DTOs, middleware
Player.Contracts/       owned Protobuf contracts and generated gRPC client/server types
Player.Test/            xUnit tests for all of the above
```

`Presentation` is the Clean Architecture layer name for the HTTP API. There is no
user interface.

## Commands

```powershell
dotnet tool restore
dotnet restore Player.Presentation.slnx
dotnet build Player.Presentation.slnx
dotnet test --solution Player.Presentation.slnx
dotnet run --project Player.Presentation/Player.Presentation.csproj
```

## Private NuGet packages

When a restore needs a private `*.Contracts` package from GitHub Packages, define
these credentials in the current PowerShell session before `dotnet restore` or
`dotnet run`:

```powershell
$env:NuGetPackageSourceCredentials_github = "Username=<github-login>;Password=<personal-access-token>;ValidAuthenticationTypes=Basic"
```

The token needs the `read:packages` scope. The `github` suffix matches the source
name in `NuGet.config`; never commit the token or add it to a tracked `.env` file.

Player pins `Dungeon.Contracts` 11.0.0 for the generated run start and abandon
requests. The standard
Dockerfile restores the package from GitHub Packages.

The development stack in `frontend-game/compose.backend.dev.yaml` uses
`Dockerfile.dev` to pack the sibling Dungeon and Leaderboard contracts locally.
Use a Dungeon checkout containing `AbandonDungeonRun` for this build.

## First profile visit

`POST /api/player/v1/me/profile` uses the authenticated gateway identity and
takes no request body. It creates the player if needed and returns only
`publicHandle`. Repeated requests reuse the same player. A first visit requires
no heroes. Missing authentication returns 401, and hidden profiles return 404.
Anonymous public profile lookups remain read-only.

## Internal gRPC contract

`Player.Contracts` owns [player_hero_v1.proto](Player.Contracts/Protos/player_hero_v1.proto)
and the generated C# types for `PlayerHeroService` and `PlayerIdentityService`.
Player also implements `RewardPlayerService` from `Reward.Contracts` for ownership
and run participation checks.

The REST API remains the client-facing interface. Locally, gRPC listens on
`http://localhost:8081`; Docker binds it only to loopback. In Kubernetes, expose
that port through an internal-only Service, never through the ingress.

Concrete gRPC service implementations in [Player.Presentation/Grpc/Services](Player.Presentation/Grpc/Services) are mapped
automatically at startup. A new service only needs to inherit from its generated
contract base class; no additional `MapGrpcService<T>()` call is needed.

The [client adapters](Player.Infrastructure/Grpc/Clients) use the generated
types from `Dungeon.Contracts` and `Leaderboard.Contracts`. Their deadlines are
configured by `Grpc:Dungeon:TimeoutSeconds` and `Grpc:Leaderboard:TimeoutSeconds`.

`Player.Contracts` has an independent release line. A change outside
`Player.Contracts/` never releases the package. When a contract release is made,
release-please creates a `contracts-vN.0.0` tag and `publish-contracts.yaml`
publishes the matching stable NuGet package to GitHub Packages. Each release
increments the major version.

[contracts.json](contracts.json) declares the versions, consumers and aliases.
The shared generator keeps NuGet references, Dockerfile.dev and Compose contexts
in sync. Use the producer PR label `contracts:preview` to opt in across declared
consumers or run **Update contract dependencies** on dev for a single consumer.
The workflow proposes each new stable major and can merge one approved bot PR
after checking the latest commit, its complete CI and the exact generated diff.
Application releases require stable contracts and verified image contents.
See the [shared contract guide](https://github.com/ProjectLanternDI3P1P2/leaderboard-backend/blob/036a2c5705b1c8078d4f8ebb1bde5bf1a14ac6ab/docs/contract-lifecycle.md)
for release matching, local Compose and retention safeguards.

The package page appears after the first release. To let a consuming repository's
GitHub Actions workflow restore the package without a personal token, grant that
repository `Read` access under **Package settings > Manage Actions access**. Its
workflow then needs `permissions: { packages: read }` and can authenticate its NuGet
source with the automatically-provided `GITHUB_TOKEN`. Developers authenticate once
on their own workstation with a personal access token (classic) scoped to
`read:packages`; neither kind of token belongs in a repository.

## Running the stack

```bash
docker compose up -d --build
```

The API listens on <http://localhost:8080>, Postgres on host port 5433, and the
RabbitMQ management UI on <http://localhost:15672> (`player` / `player`). Because
`ASPNETCORE_ENVIRONMENT` is `Development`, the OpenAPI document is served at
`/openapi/v1.json` and the Scalar UI at `/scalar`.

```bash
curl http://localhost:8080/health/live
curl http://localhost:8080/health/ready
docker compose down -v   # -v also drops the database volume
```

In Development, the application applies the service migrations and seeds example
players on startup. This template intentionally contains no EF Core migration:
create the initial migration after creating a service from it.

## Toolchain

The SDK version is pinned in `global.json`; `dotnet tool restore` installs the
coverage collector, EF Core Tools, CSharpier, and the git-hook runner declared in
`.config/dotnet-tools.json`.
Run `dotnet husky install` once per clone to enable the pre-commit hook — git
hook paths are local configuration and cannot be committed.

## Configuration

PostgreSQL is configured through the `ConnectionStrings` section.

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Host=localhost;Port=5432;Database=player;Username=player",
    "PasswordFile": "/run/secrets/postgres_password"
  }
}
```

`PasswordFile` is optional. It injects the password from a Docker or Kubernetes
secret instead of storing it in the configuration file.

## Database migrations

`Player.Infrastructure` owns both the migrations and the design-time
`PlayerDbContextFactory`, including the EF Core Design dependency. The factory
loads the Presentation configuration from the repository root and lets
`ConnectionStrings__DefaultConnection` override it.

```powershell
dotnet tool restore
dotnet tool run dotnet-ef migrations add <MigrationName> --project Player.Infrastructure --startup-project Player.Infrastructure
dotnet tool run dotnet-ef database update --project Player.Infrastructure --startup-project Player.Infrastructure
```

Development startup applies migrations before seeding. Production-like deployments
must run migrations as a controlled rollout step, never by every application instance.

For host-based development, `appsettings.Development.json` targets the Compose
PostgreSQL port `5433`. The Compose API uses its own `postgres:5432` connection.

## Asynchronous messaging

Creating a solo lobby records `player.game-session-participant-joined.v1` in the
PostgreSQL outbox in the same transaction as the lobby and its first member.
The body is a validated Protobuf `leaderboard.collection.v1.GameEventEnvelope`.
Its message ID identifies the event, its transaction ID identifies the persisted
`LobbyCreated` transition, its correlation ID identifies the lobby, and its
causation ID identifies the create-lobby command.

With `RabbitMq:Enabled` set to `true`, the worker publishes the stored bytes as a
persistent message to the durable `player.events` topic exchange and waits for
confirmation. Retries reuse the same bytes and message ID. The event stays in
the outbox while RabbitMQ is disabled or the publication fails. To collect these
events, bind Leaderboard's consumer on the same broker to the event's routing key.

### Statistics foundation

The same join contract covers the creator, invitees and matchmaking. Preserve
`occurred_at`, `game_session_id`, both actor IDs, the creator flag and the
transition ID. A match shares one transition across all its members, each
with a distinct message ID. A player leaving and rejoining with the same hero
produces a fresh transition and message ID even if the membership row is reused.
Changing the selected hero keeps the original join time. Derive lobby wait by
player and session, then attribute it to the hero at run start. Equal timestamps
alone cannot prove the order of two transitions.

For current display data, `POST /internal/hero-ranking-profiles` accepts
1–100 hero IDs. Deduplicate IDs before splitting a batch. Deleting a hero on
an active account removes its profile from this lookup. Account deletion
preserves historical hero IDs and class codes under an anonymous label with
no owner name or handle. Keep these display fields out of historical facts.
The public profile returns 404 for an anonymized account. Its active hero
list can be empty, and `completedSessionCount` counts distinct sessions with
status `Completed`, including those played with a hero since deleted.

### Ranking and achievements

Apply `TrackPlayerStatistics` before updating the service. Provision Leaderboard's
queue for the four `player.events` routes below and deploy its reader before
publishing progress. Upgrade Dungeon first to capture the full starting roster.
Player uses the generated `Leaderboard.Contracts` event types. The
[statistics producer](Player.Application/Statistics/StatisticsMessages.cs)
validates each envelope before adding it to the transactional outbox.

| Routing key | Recorded fact |
| --- | --- |
| `player.game-session-participant-joined.v1` | `origin` is `manual` or `matchmaking`. The session's `transition_seq` orders joins and departures. Members of the same matchmaking transition share its sequence. Other transitions can produce gaps. |
| `player.game-session-participant-left.v1` | `phase` is `lobby` or `run`. Only a confirmed run departure includes `run_id`. The transition ID is `transaction_id`. The envelope time is the effective departure stored by Dungeon, with the time of confirmation as fallback for legacy replies. |
| `player.hero-created.v1` | Creation and the outbox row commit together. The envelope time is the stored creation time. The message ID is the hero ID. Actor IDs and the lowercase `class_code` identify the hero and class. Live creations include the initial dungeon level. Only historical payloads may contain the legacy `hero_class_id`. |
| `player.dungeon-progress-recorded.v1` | A run closure with known starting levels records one decision per starting hero. Reasons are `victory`, `defeat`, `not_winner`, `left` and `abandoned`. Ineligible heroes keep the starting level. The envelope time is the effective end or the local confirmation time for a direct abandonment. |

A launch passes the hero and player IDs, class, XP level, personal dungeon
level and group origin to Dungeon. Join these fields with the actual run
difficulty in `DungeonRunStarted`. A level 8 hero with dungeon level 3 can
play a level 5 run and advance to dungeon level 4 after an eligible victory.
The party maximum determines run difficulty. The account's NG+ level comes
from its Player profile.

#### Import existing heroes

Run `dotnet Player.Presentation.dll --backfill-statistics` once from the deployed
image with the migration job's configuration. The command applies migrations,
writes the outbox in batches of 250 heroes and exits. Run a single importer.
The normal publisher sends the pending events. A rerun skips stored messages,
including published rows. Preserve the outbox history during this operation.

The import covers undeleted heroes of the three supported classes whose owners
have not been anonymized. Only dated creations are emitted. The historical
initial dungeon level is unknown and omitted. Each imported hero also gets a
`baseline` at observation time with equal before and after levels, explicit
`eligible=false` and no run or session. Exclude these observations from
activity, run and victory totals. The importer skips heroes already recorded at creation.

### Lobby and queue statistics

Deploy the Leaderboard reader for `GameEventEnvelope.typed_context` (field 41)
and bind its collection queue to the following routes on `player.events`.
The existing `#` binding covers them. Apply `PersistRankAvailability` before
restarting Player. The [context producer](Player.Application/Statistics/ContextMessages.cs)
writes typed Protobuf records to the outbox in the same transaction as the
decision. The reader retains support for historical JSON at field 39.

| Routing key | Decision and payload |
| --- | --- |
| `player.lobby-closed.v1` | P08 records `game_session_id`, `transition_seq`, `closed_at`, `outcome` and the final `participants` with player and hero IDs. Only `started` includes the `run_id` confirmed by Dungeon. Last departure or hero deletion produces `cancelled`. A `LobbyExpired` decision maps to `expired` if a lobby expiration policy is introduced. |
| `player.matchmaking-entry-resolved.v1` | P11 records `queue_entry_id`, `player_id`, `hero_id`, `entered_at`, `resolved_at`, `rank_at_entry`, optional `rank_known` and `outcome`. Only `matched` includes `group_id` and `game_session_id`. Track `expired` and `cancelled` separately. |
| `player.lobby-hero-changed.v1` | P15 records `game_session_id`, `player_id`, `previous_hero_id`, `hero_id`, `changed_at` and `transition_seq` only when the selected hero actually changes. Seniority stays unchanged. |

For the start rate, use distinct P01 sessions with a P08 decision as the
denominator. Use the final hero and player pairs to attribute actual starts.
A last departure leaves an empty final roster. A failed Dungeon call keeps
the lobby open. Keep a single join when a player changes hero and use P15
to follow the selection. The end of an active run emits no second P08.
There is currently no automatic lobby timeout. The queue timeout resolves
a search, independently of any lobby.

The queue uses a percentile from 0 (first) to 100 (last). A fallback value of
100 also covers unranked heroes and unavailable rankings. Use `rank_known`
to identify measured percentiles. Older entries lack this flag and retain
unknown rank availability.

For successful matchmaking wait times, subtract P11 entry from resolution
for matched tickets only. Each ticket has one message identity across retries.
Matched tickets share the lobby creation transaction with their P01 events.
Worker and cancellation transactions lock the same queue rows to prevent
conflicting decisions. Account deletion records a single ordinary cancellation
for an outstanding search, then clears all transient tickets in the same
transaction. The fact uses the usual historical IDs and timing fields and
contains no display data or deletion reason. Earlier decisions stay final.

P13 remains an optional cache invalidation event. Player has no independent
hero visibility toggle. Continue to refresh display data through
`POST /internal/hero-ranking-profiles` and honor `player.account-deleted.v1`.
Historical lobby facts cannot restore a withdrawn profile.

## Branching flow

```text
feature/xxx --merge commit--> dev --merge commit--> main --> tag + CHANGELOG
                         ^                      |
                         +----- back-merge -----+
```

- `dev` is the default branch. Open every feature pull request against it and
  merge it with a **merge commit**: every commit keeps its author and its own
  line in the history.
- Promote by opening a pull request from `dev` to `main`, also merged with a
  **merge commit**. Never squash or rebase — release-please reads the individual
  commits ([ADR-0002](./docs/adr/0002-merge-strategy-depends-on-the-target-branch.md)).
- release-please then maintains independent release pull requests on `main` for
  the application and the Protocol Buffer contracts. Merging one writes its
  changelog, bumps only its version and tags it (`vX.Y.Z` for the application,
  `contracts-vN.0.0` for contracts).
- A back-merge from `main` to `dev` follows automatically
  ([ADR-0003](./docs/adr/0003-automatic-back-merge-from-main-to-dev.md)).

Commit messages follow [Conventional Commits](https://www.conventionalcommits.org):
`feat:` and `fix:` appear in the changelog and move the version, everything else
(`chore:`, `ci:`, `refactor:`, `test:`, `docs:`, `build:`, `style:`) is hidden and
moves nothing. Since every commit reaches `main`, every commit message is checked:
by a `commit-msg` hook locally and by the `Commitlint` job in CI. The full rules
are in [docs/GIT_RULES.md](./docs/GIT_RULES.md).

## Continuous integration

| Workflow | Runs on | Does |
| --- | --- | --- |
| `ci.yaml` | PR to `dev` / `main`, push to `main` | Calls the reusable lint, test and build workflows |
| `cd.yaml` | Manual run on `dev`, application release tag `v*` | Publishes and verifies the Docker image. A manual dev run updates `dev-latest` and adds `dev-<digest>` for the same image; each application release publishes `vX.Y.Z` and updates `main-latest` with the same image. |
| `commitlint.yaml` | PR to `dev` / `main` | Checks every commit message of the pull request |
| `sonar.yaml` | PR and push to `dev`, except Dependabot | Builds and tests under the SonarScanner for .NET, uploads coverage |
| `security.yml` | PR to `dev` / `main`, push to `main` | Trivy filesystem scan, zizmor workflow audit |
| `release-please.yaml` | push to `main` | Maintains the release pull request |
| `back-merge.yaml` | after a release | Opens and merges `main` → `dev` |

Formatting is enforced by `dotnet csharpier check .`. CSharpier runs locally on
staged C# files through Husky.Net, alongside a `commit-msg` hook checking the
Conventional Commits format. Run `dotnet tool restore` then `dotnet husky install`
once per clone.

## Integration tests

`Player.Test/Integration` contains runnable examples for both a REST controller
and a gRPC service. They use `WebApplicationFactory`, PostgreSQL and Respawn.
Start the database with `docker compose up -d postgres`, then run:

```powershell
dotnet test --solution Player.Presentation.slnx --filter "FullyQualifiedName~Integration"
```

Each fixture creates and drops a unique database, then applies the service
migrations. Set
`PLAYER_TEST_DATABASE_CONNECTION` to use another administrative PostgreSQL
connection; it is never reset itself.

Set `PLAYER_TEST_RABBITMQ_HOST` to include the lobby publication test against a
RabbitMQ broker. `PLAYER_TEST_RABBITMQ_PORT` defaults to `5672`, and
`PLAYER_TEST_RABBITMQ_USER` and `PLAYER_TEST_RABBITMQ_PASSWORD` default to `guest`.
CI provisions a dedicated broker and runs this test during coverage collection.

## Repository administration

1. Create the repository **public** (SonarQube Cloud's free tier requires it).
2. Import the organisation into SonarQube Cloud and create the project, then:
   - **Branches**: delete the `dev` entry SonarQube Cloud created on its own,
     then rename the main branch from `main` to `dev` — the rename is refused
     while a branch of that name already exists. The free plan covers one
     long-lived branch, and `dev` is the one that matters (ADR-0005).
   - **Administration → Analysis method**: switch **Automatic Analysis off**.
     Left on, it competes with the scanner and every CI analysis fails.
   - **Administration → New code**: previous version (ADR-0005).
3. Add `SONAR_TOKEN` and `BOT_TOKEN` as secrets. `BOT_TOKEN`, not the default
   `GITHUB_TOKEN`: a pull request opened by the latter triggers no workflow, so
   the release pull request would never get a CI run.
4. Set `dev` as the default branch and protect both `dev` and `main`. Required
   checks: `Lint / CSharpier`, `Test / dotnet test`, `Build / dotnet build`,
   `Trivy Security Scan`, `GitHub Actions audit`, `Commitlint`,
   `SonarQube Cloud scan` (ADR-0037). The last one is skipped on Dependabot pull
   requests, which GitHub counts as a success. Keep "require linear history" **off**, or the merge
   commits this flow depends on become impossible.
5. Add one ruleset on `dev` and `main` allowing **merge commits** only, so the
   merge strategy is enforced rather than merely written down (ADR-0007). No
   bypass is needed. Disable squash and rebase merging in the repository
   settings too.
6. Enable auto-merge on the repository; the back-merge workflow uses it.
7. Keep the SonarQube identifiers in `.github/workflows/sonar.yaml` aligned with
   the Player repository.
