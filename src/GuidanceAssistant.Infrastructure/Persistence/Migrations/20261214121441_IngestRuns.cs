using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GuidanceAssistant.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class IngestRuns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IngestRuns",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Collection = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    CorpusVersion = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CompletedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IngestRuns", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IngestRuns_Collection_StartedAt",
                table: "IngestRuns",
                columns: new[] { "Collection", "StartedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IngestRuns");
        }
    }
}
