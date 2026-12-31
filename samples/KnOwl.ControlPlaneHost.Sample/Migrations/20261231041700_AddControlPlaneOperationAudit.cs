using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.Migrations
{
    /// <inheritdoc />
    public partial class AddControlPlaneOperationAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "knowl_audit");

            migrationBuilder.CreateTable(
                name: "ControlPlaneOperationAudits",
                schema: "knowl_audit",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    Action = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ResourceType = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    ResourceId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    ResourceKey = table.Column<string>(type: "nvarchar(192)", maxLength: 192, nullable: true),
                    ViewPermission = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    VersionId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    ArtifactId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: true),
                    OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Result = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    CorrelationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ControlPlaneOperationAudits", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ControlPlaneOperationAudits_CorrelationId",
                schema: "knowl_audit",
                table: "ControlPlaneOperationAudits",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_ControlPlaneOperationAudits_OccurredAtUtc",
                schema: "knowl_audit",
                table: "ControlPlaneOperationAudits",
                column: "OccurredAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_ControlPlaneOperationAudits_ResourceKey_OccurredAtUtc",
                schema: "knowl_audit",
                table: "ControlPlaneOperationAudits",
                columns: new[] { "ResourceKey", "OccurredAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ControlPlaneOperationAudits",
                schema: "knowl_audit");
        }
    }
}
