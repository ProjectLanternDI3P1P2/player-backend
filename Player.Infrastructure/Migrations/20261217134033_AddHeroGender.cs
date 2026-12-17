using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Player.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddHeroGender : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing heroes keep the look they had: the same underwear for all.
            migrationBuilder.AddColumn<string>(
                name: "gender",
                table: "hero",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "female"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "gender", table: "hero");
        }
    }
}
