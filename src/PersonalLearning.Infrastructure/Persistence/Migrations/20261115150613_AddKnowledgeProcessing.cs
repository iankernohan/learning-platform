using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalLearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKnowledgeProcessing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LastProcessingAttemptAt",
                table: "learning_sources",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProcessingAttemptCount",
                table: "learning_sources",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "ProcessingErrorCode",
                table: "learning_sources",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProcessingStatus",
                table: "learning_sources",
                type: "text",
                nullable: false,
                defaultValue: "Pending");

            migrationBuilder.CreateTable(
                name: "knowledge_concepts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Definition = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    Explanation = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Evidence = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Confidence = table.Column<double>(type: "double precision", nullable: false),
                    ReviewFlags = table.Column<string>(type: "text", nullable: false),
                    ReviewStatus = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_knowledge_concepts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_knowledge_concepts_learning_sources_SourceId",
                        column: x => x.SourceId,
                        principalTable: "learning_sources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_relationships",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    FromConceptId = table.Column<Guid>(type: "uuid", nullable: false),
                    ToConceptId = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "text", nullable: false),
                    Evidence = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Confidence = table.Column<double>(type: "double precision", nullable: false),
                    ReviewFlags = table.Column<string>(type: "text", nullable: false),
                    ReviewStatus = table.Column<string>(type: "text", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_knowledge_relationships", x => x.Id);
                    table.ForeignKey(
                        name: "FK_knowledge_relationships_knowledge_concepts_FromConceptId",
                        column: x => x.FromConceptId,
                        principalTable: "knowledge_concepts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_knowledge_relationships_knowledge_concepts_ToConceptId",
                        column: x => x.ToConceptId,
                        principalTable: "knowledge_concepts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_knowledge_relationships_learning_sources_SourceId",
                        column: x => x.SourceId,
                        principalTable: "learning_sources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "knowledge_review_events",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    SourceId = table.Column<Guid>(type: "uuid", nullable: false),
                    ConceptId = table.Column<Guid>(type: "uuid", nullable: true),
                    RelationshipId = table.Column<Guid>(type: "uuid", nullable: true),
                    Action = table.Column<string>(type: "text", nullable: false),
                    OldValue = table.Column<string>(type: "text", nullable: false),
                    NewValue = table.Column<string>(type: "text", nullable: false),
                    Note = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_knowledge_review_events", x => x.Id);
                    table.CheckConstraint("ck_knowledge_review_events_single_item", "(\"ConceptId\" IS NULL) <> (\"RelationshipId\" IS NULL)");
                    table.ForeignKey(
                        name: "FK_knowledge_review_events_knowledge_concepts_ConceptId",
                        column: x => x.ConceptId,
                        principalTable: "knowledge_concepts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_knowledge_review_events_knowledge_relationships_Relationshi~",
                        column: x => x.RelationshipId,
                        principalTable: "knowledge_relationships",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_knowledge_review_events_learning_sources_SourceId",
                        column: x => x.SourceId,
                        principalTable: "learning_sources",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_concepts_SourceId",
                table: "knowledge_concepts",
                column: "SourceId");

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_concepts_UserId_SourceId",
                table: "knowledge_concepts",
                columns: new[] { "UserId", "SourceId" });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_relationships_FromConceptId",
                table: "knowledge_relationships",
                column: "FromConceptId");

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_relationships_SourceId_FromConceptId_ToConceptId_~",
                table: "knowledge_relationships",
                columns: new[] { "SourceId", "FromConceptId", "ToConceptId", "Type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_relationships_ToConceptId",
                table: "knowledge_relationships",
                column: "ToConceptId");

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_relationships_UserId_SourceId",
                table: "knowledge_relationships",
                columns: new[] { "UserId", "SourceId" });

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_events_ConceptId",
                table: "knowledge_review_events",
                column: "ConceptId");

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_events_RelationshipId",
                table: "knowledge_review_events",
                column: "RelationshipId");

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_events_SourceId",
                table: "knowledge_review_events",
                column: "SourceId");

            migrationBuilder.CreateIndex(
                name: "IX_knowledge_review_events_UserId_SourceId_CreatedAt",
                table: "knowledge_review_events",
                columns: new[] { "UserId", "SourceId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "knowledge_review_events");

            migrationBuilder.DropTable(
                name: "knowledge_relationships");

            migrationBuilder.DropTable(
                name: "knowledge_concepts");

            migrationBuilder.DropColumn(
                name: "LastProcessingAttemptAt",
                table: "learning_sources");

            migrationBuilder.DropColumn(
                name: "ProcessingAttemptCount",
                table: "learning_sources");

            migrationBuilder.DropColumn(
                name: "ProcessingErrorCode",
                table: "learning_sources");

            migrationBuilder.DropColumn(
                name: "ProcessingStatus",
                table: "learning_sources");
        }
    }
}
