using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PubQuizCreator.Data.Migrations
{
    /// <inheritdoc />
    public partial class NotesUrgencyTiebreaker : Migration
    {
        #region Protected Methods

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AnswerDescription",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "IsTimeSensitive",
                table: "Questions");

            migrationBuilder.DropColumn(
                name: "IsTiebreaker",
                table: "Rounds");
        }

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AnswerDescription",
                table: "Questions",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "IsTimeSensitive",
                table: "Questions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsTiebreaker",
                table: "Rounds",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        #endregion Protected Methods
    }
}
