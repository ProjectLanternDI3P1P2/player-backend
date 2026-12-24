using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Player.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class TrackPlayerStatistics : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "transition_sequence",
                table: "game_session",
                type: "bigint",
                nullable: false,
                defaultValue: 0L
            );
            migrationBuilder.Sql(
                """
                UPDATE game_session s SET transition_sequence = c.total
                FROM (SELECT session_id, count(*) total FROM game_session_transition GROUP BY session_id) AS c
                WHERE s.id = c.session_id
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "transition_sequence", table: "game_session");
        }
    }
}
