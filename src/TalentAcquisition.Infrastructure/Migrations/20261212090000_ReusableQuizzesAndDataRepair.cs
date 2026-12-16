using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TalentAcquisition.Infrastructure.Migrations
{
    /// <summary>
    /// 1. Reusable quizzes: Quizzes.JobOpeningId becomes optional and a JobQuizAssignments join table links quizzes to jobs.
    ///    Every existing quiz keeps its job: it is back-filled into the join table, nothing is deleted or moved.
    /// 2. Data repair: the previous migration added Questions.IsActive / IsApproved / Difficulty and Quizzes.MaximumAttempts
    ///    with "zero" defaults, which silently hid every pre-existing question from candidates. Rows that still carry
    ///    those placeholder defaults are restored to the entity defaults.
    /// </summary>
    public partial class ReusableQuizzesAndDataRepair : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Quizzes_JobOpenings_JobOpeningId",
                table: "Quizzes");

            migrationBuilder.AlterColumn<Guid>(
                name: "JobOpeningId",
                table: "Quizzes",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.CreateTable(
                name: "JobQuizAssignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    JobOpeningId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    QuizId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_JobQuizAssignments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_JobQuizAssignments_JobOpenings_JobOpeningId",
                        column: x => x.JobOpeningId,
                        principalTable: "JobOpenings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_JobQuizAssignments_Quizzes_QuizId",
                        column: x => x.QuizId,
                        principalTable: "Quizzes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_JobQuizAssignments_JobOpeningId_QuizId",
                table: "JobQuizAssignments",
                columns: new[] { "JobOpeningId", "QuizId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_JobQuizAssignments_QuizId",
                table: "JobQuizAssignments",
                column: "QuizId");

            migrationBuilder.AddForeignKey(
                name: "FK_Quizzes_JobOpenings_JobOpeningId",
                table: "Quizzes",
                column: "JobOpeningId",
                principalTable: "JobOpenings",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Preserve every existing quiz/job relationship in the new join table.
            migrationBuilder.Sql(@"
INSERT INTO [JobQuizAssignments] ([Id], [JobOpeningId], [QuizId], [SortOrder], [CreatedUtc])
SELECT NEWID(), q.[JobOpeningId], q.[Id], 0, SYSUTCDATETIME()
FROM [Quizzes] q
WHERE q.[JobOpeningId] IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM [JobQuizAssignments] a WHERE a.[JobOpeningId] = q.[JobOpeningId] AND a.[QuizId] = q.[Id]);");

            // Data repair for rows that still hold the placeholder defaults of the previous migration.
            // Guarded + dynamic SQL: databases upgraded from the old EnsureCreated schema may not have these columns yet.
            migrationBuilder.Sql(@"
IF COL_LENGTH(N'Questions', N'Difficulty') IS NOT NULL AND COL_LENGTH(N'Questions', N'IsActive') IS NOT NULL AND COL_LENGTH(N'Questions', N'IsApproved') IS NOT NULL
    EXEC(N'UPDATE [Questions] SET [Difficulty] = N''Medium'', [IsActive] = 1, [IsApproved] = 1 WHERE [Difficulty] = N''''');");
            migrationBuilder.Sql(@"
IF COL_LENGTH(N'Quizzes', N'MaximumAttempts') IS NOT NULL AND COL_LENGTH(N'Quizzes', N'ShowResultsImmediately') IS NOT NULL
    EXEC(N'UPDATE [Quizzes] SET [MaximumAttempts] = 1, [ShowResultsImmediately] = 1 WHERE [MaximumAttempts] = 0');");
            migrationBuilder.Sql(@"
IF COL_LENGTH(N'Questions', N'CorrectOptionIndicesJson') IS NOT NULL
    EXEC(N'UPDATE [Questions] SET [CorrectOptionIndicesJson] = CONCAT(N''['', [CorrectOptionIndex], N'']'') WHERE [CorrectOptionIndicesJson] = N''[]''');");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Data repairs are intentionally not reverted. Quizzes created without a job cannot be represented
            // by the old schema, so they are attached to the first job that uses them (or the earliest job) before
            // the column becomes required again.
            migrationBuilder.Sql(@"
UPDATE q SET q.[JobOpeningId] = COALESCE(
    (SELECT TOP 1 a.[JobOpeningId] FROM [JobQuizAssignments] a WHERE a.[QuizId] = q.[Id] ORDER BY a.[CreatedUtc]),
    (SELECT TOP 1 j.[Id] FROM [JobOpenings] j ORDER BY j.[CreatedUtc]))
FROM [Quizzes] q WHERE q.[JobOpeningId] IS NULL;");

            migrationBuilder.DropForeignKey(
                name: "FK_Quizzes_JobOpenings_JobOpeningId",
                table: "Quizzes");

            migrationBuilder.DropTable(
                name: "JobQuizAssignments");

            migrationBuilder.AlterColumn<Guid>(
                name: "JobOpeningId",
                table: "Quizzes",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Quizzes_JobOpenings_JobOpeningId",
                table: "Quizzes",
                column: "JobOpeningId",
                principalTable: "JobOpenings",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
