using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.ControlPlaneHost.Sample.Migrations
{
    /// <inheritdoc />
    public partial class AddBackendMapDocumentation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BackendMapDocumentationLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    NodeKind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    NodeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BackendMapDocumentationLinks", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BackendMapDocumentationLinks_NodeKind_NodeId_VersionId",
                table: "BackendMapDocumentationLinks",
                columns: new[] { "NodeKind", "NodeId", "VersionId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BackendMapDocumentationLinks");
        }
    }
}
