using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TalentAcquisition.Infrastructure.Migrations
{
    /// <summary>
    /// Production hardening: optimistic-concurrency tokens (rowversion) on applications, jobs, quizzes and questions,
    /// the candidate's privacy-notice consent timestamp, and email-delivery tracking for notifications.
    /// Existing notifications are marked as already handled so the new email dispatcher never mails old history.
    /// </summary>
    public partial class ProductionHardening : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[] { "JobApplications", "JobOpenings", "Quizzes", "Questions" })
            {
                migrationBuilder.AddColumn<byte[]>(name: "RowVersion", table: table, type: "rowversion", rowVersion: true, nullable: true);
            }

            migrationBuilder.AddColumn<DateTime>(name: "ConsentGivenUtc", table: "JobApplications", type: "datetime2", nullable: true);
            migrationBuilder.AddColumn<int>(name: "EmailAttempts", table: "Notifications", type: "int", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<DateTime>(name: "EmailSentUtc", table: "Notifications", type: "datetime2", nullable: true);

            migrationBuilder.Sql("UPDATE [Notifications] SET [EmailSentUtc] = [CreatedUtc] WHERE [EmailSentUtc] IS NULL;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[] { "JobApplications", "JobOpenings", "Quizzes", "Questions" })
            {
                migrationBuilder.DropColumn(name: "RowVersion", table: table);
            }

            migrationBuilder.DropColumn(name: "ConsentGivenUtc", table: "JobApplications");
            migrationBuilder.DropColumn(name: "EmailAttempts", table: "Notifications");
            migrationBuilder.DropColumn(name: "EmailSentUtc", table: "Notifications");
        }
    }
}
