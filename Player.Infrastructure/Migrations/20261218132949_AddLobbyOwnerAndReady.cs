using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Player.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddLobbyOwnerAndReady : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_ready",
                table: "game_session_member",
                type: "boolean",
                nullable: false,
                defaultValue: false
            );

            migrationBuilder.AddColumn<string>(
                name: "invite_code",
                table: "game_session",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true
            );

            migrationBuilder.AddColumn<Guid>(
                name: "owner_player_id",
                table: "game_session",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000")
            );

            // Until now the creator was the only authority: it stays the owner of every session.
            migrationBuilder.Sql("UPDATE game_session SET owner_player_id = creator_player_id;");

            migrationBuilder.CreateIndex(
                name: "IX_game_session_invite_code",
                table: "game_session",
                column: "invite_code",
                unique: true,
                filter: "invite_code IS NOT NULL"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_game_session_invite_code", table: "game_session");

            migrationBuilder.DropColumn(name: "is_ready", table: "game_session_member");

            migrationBuilder.DropColumn(name: "invite_code", table: "game_session");

            migrationBuilder.DropColumn(name: "owner_player_id", table: "game_session");
        }
    }
}
