using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PubQuizCreator.Data.Migrations;

/// <inheritdoc />
public partial class TiebreakerOnCategory
    : Migration
{
    #region Protected Methods

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IsTiebreaker",
            table: "Categories");

        migrationBuilder.AddColumn<bool>(
            name: "IsTiebreaker",
            table: "Rounds",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IsTiebreaker",
            table: "Rounds");

        migrationBuilder.AddColumn<bool>(
            name: "IsTiebreaker",
            table: "Categories",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }

    #endregion Protected Methods
}
