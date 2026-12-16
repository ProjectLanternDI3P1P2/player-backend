# Gate operator endpoints with a dedicated role and serve metrics on a management port

Operator endpoints (US-PLAYER-18: list and repair stuck game sessions) require the
dedicated Keycloak realm role `player-ops`. The role is read from the `X-Roles`
header injected by the gateway (ADR-GLOB-004): the Keycloak `realm_access` claim as
JSON (`{"roles":[...]}`), with a JSON array or a comma-separated list also accepted.
Role names are compared exactly; malformed JSON grants no role.

The check is an `IAuthorizationFilter` (`OpsRoleRequiredAttribute`), so a missing
identity (401) or role (403) is rejected before model validation. The operator is
identified by `X-User-Id` and is never created as a player: operator routes do not
use `ICurrentPlayerResolver`.

Player metrics are exported by OpenTelemetry in Prometheus format on a dedicated
Kestrel management endpoint (port 8082, HTTP/1.1), separate from the public HTTP
port (8080) and the internal gRPC port (8081, HTTP/2 only).

## Considered Options

- A generic role (`admin`, a player or application role): rejected, it breaks least
  privilege and makes "who may repair" unverifiable.
- Reusing `ICurrentPlayerResolver`: rejected, it creates a player row for any
  unknown `X-User-Id`, so an operator would become a player.
- Validating the JWT in Player: rejected by ADR-GLOB-004.
- OTLP export: no collector is installed yet; Prometheus scraping works without one.
- `/metrics` on port 8080: rejected, it would sit behind the ingress.

## Consequences

- Operator routes are also served on 8080 and rely on the gateway stripping
  client-supplied `X-User-Id`/`X-Roles` headers (ADR-GLOB-004).
- `/metrics` is restricted with `RequireHost("*:8082")`, which matches the `Host`
  header, not the listening port. A caller on the internal network can forge it;
  this is accepted because the gateway never routes `/metrics` and the metrics
  carry no sensitive data. The Kubernetes Service that exposes 8082 must stay
  internal-only (ClusterIP, never referenced by an ingress route), like 8081.
- The Prometheus exporter (`OpenTelemetry.Exporter.Prometheus.AspNetCore`) only
  exists as a prerelease (1.22.0-beta.1, while the other OpenTelemetry packages
  are 1.22.0 stable). Its scope is small (scrape endpoint only), but breaking
  changes are possible: check its changelog on every upgrade. Moving to OTLP
  becomes the option once a collector is installed.
- Player gets no heartbeat during a run: `LastActiveAt` only moves on status
  transitions. The inactivity threshold (240 min by default) must therefore stay
  above the longest legitimate run, or live runs are reported as stuck.
- The stuck session count runs every minute on every replica; the partial index
  `IX_game_session_stuck_candidates` keeps it cheap as the table grows. The list
  and its `totalCount` are two queries, so they may differ by a few sessions.
- Every replica publishes the same database-wide stuck session count: aggregate
  `player_sessions_stuck` with `max()`, never `sum()`.
- The `player-ops` role must exist in Keycloak and be granted only to operators.
