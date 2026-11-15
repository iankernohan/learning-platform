using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalLearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRetrievalItemRelationshipProvenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RelationshipEvidence",
                table: "retrieval_items",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "RelationshipId",
                table: "retrieval_items",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_retrieval_items_RelationshipId",
                table: "retrieval_items",
                column: "RelationshipId");

            migrationBuilder.AddForeignKey(
                name: "FK_retrieval_items_knowledge_relationships_RelationshipId",
                table: "retrieval_items",
                column: "RelationshipId",
                principalTable: "knowledge_relationships",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_retrieval_items_knowledge_relationships_RelationshipId",
                table: "retrieval_items");

            migrationBuilder.DropIndex(
                name: "IX_retrieval_items_RelationshipId",
                table: "retrieval_items");

            migrationBuilder.DropColumn(
                name: "RelationshipEvidence",
                table: "retrieval_items");

            migrationBuilder.DropColumn(
                name: "RelationshipId",
                table: "retrieval_items");
        }
    }
}
