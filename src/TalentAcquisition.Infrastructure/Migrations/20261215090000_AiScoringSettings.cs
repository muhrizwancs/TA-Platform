using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TalentAcquisition.Infrastructure.Migrations
{
    /// <summary>AI scoring: key/value SystemSettings table (the API key is stored encrypted) and a per-job scoring-mode override.</summary>
    public partial class AiScoringSettings : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(name: "UseAiScoring", table: "JobOpenings", type: "bit", nullable: true);

            migrationBuilder.CreateTable(
                name: "SystemSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Value = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table => { table.PrimaryKey("PK_SystemSettings", x => x.Id); });

            migrationBuilder.CreateIndex(name: "IX_SystemSettings_Key", table: "SystemSettings", column: "Key", unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "SystemSettings");
            migrationBuilder.DropColumn(name: "UseAiScoring", table: "JobOpenings");
        }
    }
}
