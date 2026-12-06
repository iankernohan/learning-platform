using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalLearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewReminders : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EmailRemindersEnabled",
                table: "review_preferences",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ReminderEmail",
                table: "review_preferences",
                type: "character varying(320)",
                maxLength: 320,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ReminderHourLocal",
                table: "review_preferences",
                type: "integer",
                nullable: false,
                defaultValue: 9);

            migrationBuilder.AddColumn<string>(
                name: "ReminderTimeZone",
                table: "review_preferences",
                type: "character varying(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "UTC");

            migrationBuilder.CreateTable(
                name: "review_reminder_dispatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    DispatchDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DueCount = table.Column<int>(type: "integer", nullable: false),
                    OverdueCount = table.Column<int>(type: "integer", nullable: false),
                    TopicCount = table.Column<int>(type: "integer", nullable: false),
                    DispatchedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_reminder_dispatches", x => x.Id);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_review_preferences_reminder_hour_local",
                table: "review_preferences",
                sql: "\"ReminderHourLocal\" BETWEEN 0 AND 23");

            migrationBuilder.CreateIndex(
                name: "IX_review_reminder_dispatches_UserId_DispatchDate",
                table: "review_reminder_dispatches",
                columns: new[] { "UserId", "DispatchDate" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "review_reminder_dispatches");

            migrationBuilder.DropCheckConstraint(
                name: "CK_review_preferences_reminder_hour_local",
                table: "review_preferences");

            migrationBuilder.DropColumn(
                name: "EmailRemindersEnabled",
                table: "review_preferences");

            migrationBuilder.DropColumn(
                name: "ReminderEmail",
                table: "review_preferences");

            migrationBuilder.DropColumn(
                name: "ReminderHourLocal",
                table: "review_preferences");

            migrationBuilder.DropColumn(
                name: "ReminderTimeZone",
                table: "review_preferences");
        }
    }
}
