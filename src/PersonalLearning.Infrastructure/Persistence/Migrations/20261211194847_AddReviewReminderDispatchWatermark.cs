using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalLearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewReminderDispatchWatermark : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_review_reminder_dispatches_UserId_DispatchDate_Channel",
                table: "review_reminder_dispatches");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LatestDueAtNotified",
                table: "review_reminder_dispatches",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTimeOffset(new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)));

            migrationBuilder.Sql(
                """
                UPDATE review_reminder_dispatches
                SET "LatestDueAtNotified" = "DispatchedAt"
                WHERE "LatestDueAtNotified" = TIMESTAMPTZ '-infinity'
                   OR "LatestDueAtNotified" = TIMESTAMPTZ '0001-01-01 00:00:00+00';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_review_reminder_dispatches_watermark",
                table: "review_reminder_dispatches",
                columns: new[] { "UserId", "DispatchDate", "Channel", "LatestDueAtNotified" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_review_reminder_dispatches_watermark",
                table: "review_reminder_dispatches");

            migrationBuilder.DropColumn(
                name: "LatestDueAtNotified",
                table: "review_reminder_dispatches");

            migrationBuilder.CreateIndex(
                name: "IX_review_reminder_dispatches_UserId_DispatchDate_Channel",
                table: "review_reminder_dispatches",
                columns: new[] { "UserId", "DispatchDate", "Channel" },
                unique: true);
        }
    }
}
