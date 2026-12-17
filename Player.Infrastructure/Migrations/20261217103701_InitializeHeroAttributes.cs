using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Player.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class InitializeHeroAttributes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Freeze the class values here so later balance changes cannot alter this migration.
            migrationBuilder.Sql(
                """
                UPDATE hero AS h
                SET strength = stats.strength,
                    endurance = stats.endurance,
                    agility = stats.agility,
                    intelligence = stats.intelligence
                FROM (VALUES
                    ('warrior', 18, 16,  9,  7),
                    ('shaman',   8, 13, 12, 17),
                    ('mage',     6,  9, 14, 20)
                ) AS stats(class_code, strength, endurance, agility, intelligence)
                WHERE h.class_code = stats.class_code
                  AND h.strength = 0 AND h.endurance = 0
                  AND h.agility = 0 AND h.intelligence = 0;
                """
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // A rollback cannot distinguish repaired heroes from heroes with identical stats.
            // Preserve their attributes to avoid erasing valid player data.
        }
    }
}
