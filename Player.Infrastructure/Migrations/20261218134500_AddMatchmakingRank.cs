using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Player.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddMatchmakingRank : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_matchmaking_queue_entry_hero_id",
                table: "matchmaking_queue_entry"
            );

            migrationBuilder.DropIndex(
                name: "IX_matchmaking_queue_entry_player_id",
                table: "matchmaking_queue_entry"
            );

            migrationBuilder.AddColumn<int>(
                name: "rank_at_entry",
                table: "matchmaking_queue_entry",
                type: "integer",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.CreateIndex(
                name: "IX_matchmaking_queue_entry_hero_waiting",
                table: "matchmaking_queue_entry",
                column: "hero_id",
                unique: true,
                filter: "status = 'Waiting'"
            );

            migrationBuilder.CreateIndex(
                name: "IX_matchmaking_queue_entry_player_waiting",
                table: "matchmaking_queue_entry",
                column: "player_id",
                unique: true,
                filter: "status = 'Waiting'"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_matchmaking_queue_entry_hero_waiting",
                table: "matchmaking_queue_entry"
            );

            migrationBuilder.DropIndex(
                name: "IX_matchmaking_queue_entry_player_waiting",
                table: "matchmaking_queue_entry"
            );

            migrationBuilder.DropColumn(name: "rank_at_entry", table: "matchmaking_queue_entry");

            migrationBuilder.CreateIndex(
                name: "IX_matchmaking_queue_entry_hero_id",
                table: "matchmaking_queue_entry",
                column: "hero_id"
            );

            migrationBuilder.CreateIndex(
                name: "IX_matchmaking_queue_entry_player_id",
                table: "matchmaking_queue_entry",
                column: "player_id"
            );
        }
    }
}
