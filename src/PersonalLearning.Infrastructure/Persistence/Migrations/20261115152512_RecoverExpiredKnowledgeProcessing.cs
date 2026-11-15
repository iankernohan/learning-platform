using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PersonalLearning.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RecoverExpiredKnowledgeProcessing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ProcessingAttemptId",
                table: "learning_sources",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ProcessingLeaseExpiresAt",
                table: "learning_sources",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ProcessingAttemptId",
                table: "learning_sources");

            migrationBuilder.DropColumn(
                name: "ProcessingLeaseExpiresAt",
                table: "learning_sources");
        }
    }
}
