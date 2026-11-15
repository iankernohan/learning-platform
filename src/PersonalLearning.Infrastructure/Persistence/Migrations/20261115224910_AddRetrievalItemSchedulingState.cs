using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalLearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRetrievalItemSchedulingState : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "retrieval_item_scheduling_states",
                columns: table => new
                {
                    RetrievalItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    CardId = table.Column<Guid>(type: "uuid", nullable: false),
                    State = table.Column<string>(type: "text", nullable: false),
                    Step = table.Column<int>(type: "integer", nullable: true),
                    Stability = table.Column<double>(type: "double precision", nullable: true),
                    Difficulty = table.Column<double>(type: "double precision", nullable: true),
                    Due = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    LastReview = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_retrieval_item_scheduling_states", x => x.RetrievalItemId);
                    table.ForeignKey(
                        name: "FK_retrieval_item_scheduling_states_retrieval_items_RetrievalI~",
                        column: x => x.RetrievalItemId,
                        principalTable: "retrieval_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.Sql("""
                INSERT INTO retrieval_item_scheduling_states
                    ("RetrievalItemId", "CardId", "State", "Step", "Stability", "Difficulty", "Due", "LastReview")
                SELECT "Id", "Id", 'New', NULL, NULL, NULL, "CreatedAt", NULL
                FROM retrieval_items;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "retrieval_item_scheduling_states");
        }
    }
}
