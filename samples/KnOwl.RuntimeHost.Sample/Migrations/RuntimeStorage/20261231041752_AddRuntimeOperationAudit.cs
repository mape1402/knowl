using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.RuntimeHost.Migrations.RuntimeStorage
{
    /// <inheritdoc />
    public partial class AddRuntimeOperationAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "knowl_audit");

            migrationBuilder.CreateTable(
                name: "RuntimeOperationAudits",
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
                    table.PrimaryKey("PK_RuntimeOperationAudits", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RuntimeOperationAudits_CorrelationId",
                schema: "knowl_audit",
                table: "RuntimeOperationAudits",
                column: "CorrelationId");

            migrationBuilder.CreateIndex(
                name: "IX_RuntimeOperationAudits_OccurredAtUtc",
                schema: "knowl_audit",
                table: "RuntimeOperationAudits",
                column: "OccurredAtUtc");

            migrationBuilder.CreateIndex(
                name: "IX_RuntimeOperationAudits_ResourceKey_OccurredAtUtc",
                schema: "knowl_audit",
                table: "RuntimeOperationAudits",
                columns: new[] { "ResourceKey", "OccurredAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RuntimeOperationAudits",
                schema: "knowl_audit");
        }
    }
}
