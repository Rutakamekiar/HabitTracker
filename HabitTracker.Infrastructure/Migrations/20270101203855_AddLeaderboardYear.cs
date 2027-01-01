using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HabitTracker.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaderboardYear : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Year",
                table: "LeaderboardMessages",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // The table was created on 1 January 2027, so every stored message shows 2027
            migrationBuilder.Sql("""UPDATE "LeaderboardMessages" SET "Year" = 2027;""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Year",
                table: "LeaderboardMessages");
        }
    }
}
