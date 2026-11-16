using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalLearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "review_sessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CurrentItemIndex = table.Column<int>(type: "integer", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_sessions", x => x.Id);
                    table.UniqueConstraint("AK_review_sessions_UserId_Id", x => new { x.UserId, x.Id });
                });

            migrationBuilder.CreateTable(
                name: "review_session_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SessionId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    RetrievalItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    Prompt = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ExerciseType = table.Column<string>(type: "text", nullable: false),
                    IsNew = table.Column<bool>(type: "boolean", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_session_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_review_session_items_retrieval_items_RetrievalItemId",
                        column: x => x.RetrievalItemId,
                        principalTable: "retrieval_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_review_session_items_review_sessions_UserId_SessionId",
                        columns: x => new { x.UserId, x.SessionId },
                        principalTable: "review_sessions",
                        principalColumns: new[] { "UserId", "Id" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_review_session_items_RetrievalItemId",
                table: "review_session_items",
                column: "RetrievalItemId");

            migrationBuilder.CreateIndex(
                name: "IX_review_session_items_SessionId_Order",
                table: "review_session_items",
                columns: new[] { "SessionId", "Order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_review_session_items_SessionId_RetrievalItemId",
                table: "review_session_items",
                columns: new[] { "SessionId", "RetrievalItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_review_session_items_UserId_IsNew",
                table: "review_session_items",
                columns: new[] { "UserId", "IsNew" });

            migrationBuilder.CreateIndex(
                name: "IX_review_session_items_UserId_SessionId",
                table: "review_session_items",
                columns: new[] { "UserId", "SessionId" });

            migrationBuilder.CreateIndex(
                name: "IX_review_sessions_UserId_CompletedAt",
                table: "review_sessions",
                columns: new[] { "UserId", "CompletedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "review_session_items");

            migrationBuilder.DropTable(
                name: "review_sessions");
        }
    }
}
