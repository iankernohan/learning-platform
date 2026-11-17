using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalLearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewPreferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "review_preferences",
                columns: table => new
                {
                    UserId = table.Column<string>(type: "text", nullable: false),
                    TargetDurationMinutes = table.Column<int>(type: "integer", nullable: false),
                    MaximumDueItemsPerSession = table.Column<int>(type: "integer", nullable: false),
                    MaximumNewItemsPerUtcDay = table.Column<int>(type: "integer", nullable: false),
                    DesiredRetention = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_preferences", x => x.UserId);
                    table.CheckConstraint("CK_review_preferences_desired_retention", "\"DesiredRetention\" BETWEEN 0.7 AND 0.99");
                    table.CheckConstraint("CK_review_preferences_maximum_due_items", "\"MaximumDueItemsPerSession\" BETWEEN 1 AND 100");
                    table.CheckConstraint("CK_review_preferences_maximum_new_items", "\"MaximumNewItemsPerUtcDay\" BETWEEN 0 AND 50");
                    table.CheckConstraint("CK_review_preferences_target_duration", "\"TargetDurationMinutes\" BETWEEN 1 AND 120");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "review_preferences");
        }
    }
}
