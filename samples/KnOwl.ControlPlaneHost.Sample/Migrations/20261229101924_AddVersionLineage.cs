using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.ControlPlaneHost.Sample.Migrations
{
    /// <inheritdoc />
    public partial class AddVersionLineage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "InventoryDependencies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DependentKind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    DependentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TargetKind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    TargetId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryDependencies", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "InventoryDeprecations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    VersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReplacementId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_InventoryDeprecations", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_InventoryDependencies_DependentKind_DependentId_TargetKind_TargetId",
                table: "InventoryDependencies",
                columns: new[] { "DependentKind", "DependentId", "TargetKind", "TargetId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_InventoryDeprecations_Kind_VersionId",
                table: "InventoryDeprecations",
                columns: new[] { "Kind", "VersionId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "InventoryDependencies");

            migrationBuilder.DropTable(
                name: "InventoryDeprecations");
        }
    }
}
