using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Player.Infrastructure.Migrations;

/// <summary>
/// Tracks the lifecycle of a game session: the creation timestamp becomes part of the session,
/// and the status catalogue gains Paused and Defeated while Started is dropped. Existing rows
/// are moved to the new catalogue: the legacy <c>Started</c> status is folded into
/// <c>Active</c> and a lost run, which was closed as <c>Failed</c> with the <c>Defeat</c>
/// cause, becomes <c>Defeated</c>.
/// </summary>
/// <remarks>
/// An earlier version of this change was published under another migration id and may already
/// have run on a preview database, so the column is added only when missing. The column keeps
/// its <c>now()</c> default so that the previous version of Player, which does not write
/// <c>created_at</c>, still inserts sessions while both versions run side by side.
/// </remarks>
public partial class TrackSessionLifecycle : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            "ALTER TABLE game_session ADD COLUMN IF NOT EXISTS created_at timestamp with time zone NOT NULL DEFAULT now();"
        );

        // A session was created by its first transition; fall back to its first known date.
        migrationBuilder.Sql(
            """
            UPDATE game_session AS session
            SET created_at = COALESCE(
                (SELECT MIN(transition.occurred_at)
                 FROM game_session_transition AS transition
                 WHERE transition.session_id = session.id),
                session.started_at,
                session.last_active_at,
                session.created_at
            );
            """
        );

        migrationBuilder.Sql("UPDATE game_session SET status = 'Active' WHERE status = 'Started';");
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET source_status = 'Active' WHERE source_status = 'Started';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET target_status = 'Active' WHERE target_status = 'Started';"
        );

        migrationBuilder.Sql(
            "UPDATE game_session SET status = 'Defeated' WHERE status = 'Failed' AND termination_reason = 'Defeat';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET target_status = 'Defeated' WHERE target_status = 'Failed' AND cause = 'Defeat';"
        );
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Paused did not exist: a paused session was running.
        migrationBuilder.Sql("UPDATE game_session SET status = 'Active' WHERE status = 'Paused';");
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET source_status = 'Active' WHERE source_status = 'Paused';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET target_status = 'Active' WHERE target_status = 'Paused';"
        );

        // Defeated did not exist: a defeat was closed as Failed. Started was folded into Active,
        // which the previous code reads the same way, so it is not split back.
        migrationBuilder.Sql(
            "UPDATE game_session SET status = 'Failed' WHERE status = 'Defeated';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET source_status = 'Failed' WHERE source_status = 'Defeated';"
        );
        migrationBuilder.Sql(
            "UPDATE game_session_transition SET target_status = 'Failed' WHERE target_status = 'Defeated';"
        );

        migrationBuilder.Sql("ALTER TABLE game_session DROP COLUMN IF EXISTS created_at;");
    }
}
