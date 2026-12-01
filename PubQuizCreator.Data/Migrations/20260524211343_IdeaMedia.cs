using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PubQuizCreator.Data.Migrations
{
    /// <inheritdoc />
    public partial class IdeaMedia : Migration
    {
        #region Protected Methods

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "MediaFile",
                table: "Ideas");

            migrationBuilder.DropColumn(
                name: "MediaType",
                table: "Ideas");
        }

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "MediaFile",
                table: "Ideas",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MediaType",
                table: "Ideas",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        #endregion Protected Methods
    }
}
