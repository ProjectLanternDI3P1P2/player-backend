using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Player.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddGameSessionStuckCandidatesIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_game_session_stuck_candidates",
                table: "game_session",
                columns: new[] { "last_active_at", "started_at" },
                filter: "status IN ('Pending', 'Active') AND ended_at IS NULL"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_game_session_stuck_candidates",
                table: "game_session"
            );
        }
    }
}
