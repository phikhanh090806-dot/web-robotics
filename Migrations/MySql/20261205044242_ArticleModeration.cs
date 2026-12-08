using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace web_robotics.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ArticleModeration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReviewStatus",
                table: "Articles",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SubmittedById",
                table: "Articles",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Articles_ReviewStatus_Id",
                table: "Articles",
                columns: new[] { "ReviewStatus", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_Articles_SubmittedById_Id",
                table: "Articles",
                columns: new[] { "SubmittedById", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Articles_ReviewStatus_Id",
                table: "Articles");

            migrationBuilder.DropIndex(
                name: "IX_Articles_SubmittedById_Id",
                table: "Articles");

            migrationBuilder.DropColumn(
                name: "ReviewStatus",
                table: "Articles");

            migrationBuilder.DropColumn(
                name: "SubmittedById",
                table: "Articles");
        }
    }
}
