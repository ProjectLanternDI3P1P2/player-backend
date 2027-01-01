using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Player.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AllocateHeroAttributes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "allocated_agility",
                table: "hero",
                type: "integer",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.AddColumn<int>(
                name: "allocated_endurance",
                table: "hero",
                type: "integer",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.AddColumn<int>(
                name: "allocated_intelligence",
                table: "hero",
                type: "integer",
                nullable: false,
                defaultValue: 0
            );

            migrationBuilder.AddColumn<int>(
                name: "allocated_strength",
                table: "hero",
                type: "integer",
                nullable: false,
                defaultValue: 0
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "allocated_agility", table: "hero");

            migrationBuilder.DropColumn(name: "allocated_endurance", table: "hero");

            migrationBuilder.DropColumn(name: "allocated_intelligence", table: "hero");

            migrationBuilder.DropColumn(name: "allocated_strength", table: "hero");
        }
    }
}
