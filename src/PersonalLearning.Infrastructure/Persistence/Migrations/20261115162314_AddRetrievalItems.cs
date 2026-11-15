using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalLearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRetrievalItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "retrieval_items",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Prompt = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    ExerciseType = table.Column<string>(type: "text", nullable: false),
                    ReferenceAnswer = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    EvaluationRubric = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    KnowledgeFingerprint = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    GenerationOrdinal = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_retrieval_items", x => x.Id);
                    table.ForeignKey(
                        name: "FK_retrieval_items_learning_sources_SourceId",
                        column: x => x.SourceId,
                        principalTable: "learning_sources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "retrieval_item_concepts",
                columns: table => new
                {
                    RetrievalItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConceptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Evidence = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_retrieval_item_concepts", x => new { x.RetrievalItemId, x.ConceptId });
                    table.ForeignKey(
                        name: "FK_retrieval_item_concepts_knowledge_concepts_ConceptId",
                        column: x => x.ConceptId,
                        principalTable: "knowledge_concepts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_retrieval_item_concepts_retrieval_items_RetrievalItemId",
                        column: x => x.RetrievalItemId,
                        principalTable: "retrieval_items",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_retrieval_item_concepts_ConceptId",
                table: "retrieval_item_concepts",
                column: "ConceptId");

            migrationBuilder.CreateIndex(
                name: "IX_retrieval_items_SourceId",
                table: "retrieval_items",
                column: "SourceId");

            migrationBuilder.CreateIndex(
                name: "IX_retrieval_items_UserId_SourceId",
                table: "retrieval_items",
                columns: new[] { "UserId", "SourceId" });

            migrationBuilder.CreateIndex(
                name: "IX_retrieval_items_UserId_SourceId_KnowledgeFingerprint_Genera~",
                table: "retrieval_items",
                columns: new[] { "UserId", "SourceId", "KnowledgeFingerprint", "GenerationOrdinal" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "retrieval_item_concepts");

            migrationBuilder.DropTable(
                name: "retrieval_items");
        }
    }
}
