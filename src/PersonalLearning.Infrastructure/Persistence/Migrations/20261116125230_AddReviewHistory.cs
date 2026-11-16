using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalLearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Answer",
                table: "review_session_items",
                type: "character varying(10000)",
                maxLength: 10000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EvaluationJson",
                table: "review_session_items",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FollowUpAnswer",
                table: "review_session_items",
                type: "character varying(10000)",
                maxLength: 10000,
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_review_session_items_UserId_Id",
                table: "review_session_items",
                columns: new[] { "UserId", "Id" });

            migrationBuilder.CreateTable(
                name: "review_logs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    ReviewSessionItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    RetrievalItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Prompt = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ExerciseType = table.Column<string>(type: "text", nullable: false),
                    Answer = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    FollowUpAnswer = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: true),
                    EvaluationJson = table.Column<string>(type: "text", nullable: false),
                    SuggestedRating = table.Column<string>(type: "text", nullable: false),
                    ConfirmedRating = table.Column<string>(type: "text", nullable: false),
                    SchedulingStateJson = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_logs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_review_logs_review_session_items_UserId_ReviewSessionItemId",
                        columns: x => new { x.UserId, x.ReviewSessionItemId },
                        principalTable: "review_session_items",
                        principalColumns: new[] { "UserId", "Id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_review_logs_ReviewSessionItemId",
                table: "review_logs",
                column: "ReviewSessionItemId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_review_logs_UserId_ReviewedAt",
                table: "review_logs",
                columns: new[] { "UserId", "ReviewedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_review_logs_UserId_ReviewSessionItemId",
                table: "review_logs",
                columns: new[] { "UserId", "ReviewSessionItemId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "review_logs");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_review_session_items_UserId_Id",
                table: "review_session_items");

            migrationBuilder.DropColumn(
                name: "Answer",
                table: "review_session_items");

            migrationBuilder.DropColumn(
                name: "EvaluationJson",
                table: "review_session_items");

            migrationBuilder.DropColumn(
                name: "FollowUpAnswer",
                table: "review_session_items");
        }
    }
}
