using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PubQuizCreator.Data.Migrations;

/// <inheritdoc />
public partial class Contributors
    : Migration
{
    #region Protected Methods

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Ideas_Contributors_ContributorId",
            table: "Ideas");

        migrationBuilder.DropTable(
            name: "Contributors");

        migrationBuilder.DropIndex(
            name: "IX_Ideas_ContributorId",
            table: "Ideas");

        migrationBuilder.DropColumn(
            name: "ContributorId",
            table: "Ideas");
    }

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ContributorId",
            table: "Ideas",
            type: "uuid",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "Contributors",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Name = table.Column<string>(type: "text", nullable: false),
                TokenHash = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Contributors", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Ideas_ContributorId",
            table: "Ideas",
            column: "ContributorId");

        migrationBuilder.CreateIndex(
            name: "IX_Contributors_TokenHash",
            table: "Contributors",
            column: "TokenHash",
            unique: true);

        migrationBuilder.AddForeignKey(
            name: "FK_Ideas_Contributors_ContributorId",
            table: "Ideas",
            column: "ContributorId",
            principalTable: "Contributors",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    #endregion Protected Methods
}
