using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.ControlPlaneHost.Sample.Migrations
{
    /// <summary>Retains explicit publication recovery notes without inventing legacy review decisions.</summary>
    public partial class AddReviewApplicationNotes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ApplicationNote",
                table: "ContractReviews",
                type: "nvarchar(2000)",
                maxLength: 2000,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [ContractReviews] WHERE [ApplicationNote] IS NOT NULL) THROW 50001, 'Preserve application provenance before removing this column.', 1;");
            migrationBuilder.DropColumn(
                name: "ApplicationNote",
                table: "ContractReviews");
        }
    }
}
