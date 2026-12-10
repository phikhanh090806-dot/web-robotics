using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace web_robotics.Migrations.MySql
{
    /// <inheritdoc />
    public partial class RemoveProjectCommentApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsApproved",
                table: "ProjectComments");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsApproved",
                table: "ProjectComments",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: true);
        }
    }
}
