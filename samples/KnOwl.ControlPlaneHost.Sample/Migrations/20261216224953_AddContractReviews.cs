using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.ControlPlaneHost.Sample.Migrations
{
    /// <summary>Adds durable review history and additive version concurrency reservations.</summary>
    public partial class AddContractReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ActiveReviewId",
                table: "EventVersions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Revision",
                table: "EventVersions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<Guid>(
                name: "ActiveReviewId",
                table: "CommandVersions",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "Revision",
                table: "CommandVersions",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.CreateTable(
                name: "ContractReviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    DefinitionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    VersionNumber = table.Column<string>(type: "nvarchar(13)", maxLength: 13, nullable: false),
                    Comment = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PayloadSchemaJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    ContentHash = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Fingerprint = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Operation = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    SourceStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    TargetStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Decision = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Application = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    RequestedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    RequestedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DecidedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    DecidedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecisionReason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ClosedBy = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    ClosedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AbortReason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    ResultArtifactId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Provenance = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractReviews", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContractReviews_Application_Decision_RequestedAtUtc",
                table: "ContractReviews",
                columns: new[] { "Application", "Decision", "RequestedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ContractReviews_Kind_VersionId_RequestedAtUtc",
                table: "ContractReviews",
                columns: new[] { "Kind", "VersionId", "RequestedAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [ContractReviews]) OR EXISTS (SELECT 1 FROM [EventVersions] WHERE [ActiveReviewId] IS NOT NULL) OR EXISTS (SELECT 1 FROM [CommandVersions] WHERE [ActiveReviewId] IS NOT NULL) THROW 50001, 'Export and deliberately preserve review history and reservations before removing this schema.', 1;");
            migrationBuilder.DropTable(
                name: "ContractReviews");

            migrationBuilder.DropColumn(
                name: "ActiveReviewId",
                table: "EventVersions");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "EventVersions");

            migrationBuilder.DropColumn(
                name: "ActiveReviewId",
                table: "CommandVersions");

            migrationBuilder.DropColumn(
                name: "Revision",
                table: "CommandVersions");
        }
    }
}
