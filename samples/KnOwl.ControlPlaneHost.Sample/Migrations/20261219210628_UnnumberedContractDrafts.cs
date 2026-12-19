using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.ControlPlaneHost.Sample.Migrations
{
    /// <summary>Allows multiple unnumbered drafts while preserving unique assigned contract versions.</summary>
    public partial class UnnumberedContractDrafts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_EventVersions_EventDefinitionId_VersionNumber",
                table: "EventVersions");

            migrationBuilder.DropIndex(
                name: "IX_CommandVersions_CommandDefinitionId_VersionNumber",
                table: "CommandVersions");

            migrationBuilder.CreateIndex(
                name: "IX_EventVersions_EventDefinitionId_VersionNumber",
                table: "EventVersions",
                columns: new[] { "EventDefinitionId", "VersionNumber" },
                unique: true,
                filter: "[VersionNumber] <> ''");

            migrationBuilder.CreateIndex(
                name: "IX_CommandVersions_CommandDefinitionId_VersionNumber",
                table: "CommandVersions",
                columns: new[] { "CommandDefinitionId", "VersionNumber" },
                unique: true,
                filter: "[VersionNumber] <> ''");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM EventVersions WHERE VersionNumber='' GROUP BY EventDefinitionId HAVING COUNT(*)>1)
                   OR EXISTS (SELECT 1 FROM CommandVersions WHERE VersionNumber='' GROUP BY CommandDefinitionId HAVING COUNT(*)>1)
                    THROW 50001, 'Cannot restore legacy uniqueness while a contract has multiple unnumbered drafts. Preserve and reconcile those drafts first.', 1;
                """);

            migrationBuilder.DropIndex(
                name: "IX_EventVersions_EventDefinitionId_VersionNumber",
                table: "EventVersions");

            migrationBuilder.DropIndex(
                name: "IX_CommandVersions_CommandDefinitionId_VersionNumber",
                table: "CommandVersions");

            migrationBuilder.CreateIndex(
                name: "IX_EventVersions_EventDefinitionId_VersionNumber",
                table: "EventVersions",
                columns: new[] { "EventDefinitionId", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CommandVersions_CommandDefinitionId_VersionNumber",
                table: "CommandVersions",
                columns: new[] { "CommandDefinitionId", "VersionNumber" },
                unique: true);
        }
    }
}
