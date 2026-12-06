using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalLearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewReminderDispatchChannel : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_review_reminder_dispatches_UserId_DispatchDate",
                table: "review_reminder_dispatches");

            migrationBuilder.AddColumn<string>(
                name: "Channel",
                table: "review_reminder_dispatches",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                defaultValue: "email");

            migrationBuilder.CreateIndex(
                name: "IX_review_reminder_dispatches_UserId_DispatchDate_Channel",
                table: "review_reminder_dispatches",
                columns: new[] { "UserId", "DispatchDate", "Channel" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_review_reminder_dispatches_UserId_DispatchDate_Channel",
                table: "review_reminder_dispatches");

            migrationBuilder.DropColumn(
                name: "Channel",
                table: "review_reminder_dispatches");

            migrationBuilder.CreateIndex(
                name: "IX_review_reminder_dispatches_UserId_DispatchDate",
                table: "review_reminder_dispatches",
                columns: new[] { "UserId", "DispatchDate" },
                unique: true);
        }
    }
}
