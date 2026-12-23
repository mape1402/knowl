using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.ControlPlaneHost.Sample.Migrations
{
    /// <inheritdoc />
    public partial class AddBoundedContextRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BoundedContextVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    VersionNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    OwnerTeam = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Lifecycle = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BoundedContextVersions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ServiceVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BoundedContextId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    VersionNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    OwnerTeam = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Lifecycle = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceVersions", x => x.Id);
                    table.UniqueConstraint("AK_ServiceVersions_Id_BoundedContextId", x => new { x.Id, x.BoundedContextId });
                    table.ForeignKey(
                        name: "FK_ServiceVersions_BoundedContextVersions_BoundedContextId",
                        column: x => x.BoundedContextId,
                        principalTable: "BoundedContextVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContractOwnerAssignments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ContractVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CommandVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BoundedContextId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractOwnerAssignments", x => x.Id);
                    table.CheckConstraint("CK_ContractOwnerAssignments_OneContractVersion", "([ContractType] = 'Event' AND [EventVersionId] IS NOT NULL AND [EventVersionId] = [ContractVersionId] AND [CommandVersionId] IS NULL) OR ([ContractType] = 'Command' AND [CommandVersionId] IS NOT NULL AND [CommandVersionId] = [ContractVersionId] AND [EventVersionId] IS NULL)");
                    table.ForeignKey(
                        name: "FK_ContractOwnerAssignments_BoundedContextVersions_BoundedContextId",
                        column: x => x.BoundedContextId,
                        principalTable: "BoundedContextVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractOwnerAssignments_CommandVersions_CommandVersionId",
                        column: x => x.CommandVersionId,
                        principalTable: "CommandVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractOwnerAssignments_EventVersions_EventVersionId",
                        column: x => x.EventVersionId,
                        principalTable: "EventVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractOwnerAssignments_ServiceVersions_ServiceId_BoundedContextId",
                        columns: x => new { x.ServiceId, x.BoundedContextId },
                        principalTable: "ServiceVersions",
                        principalColumns: new[] { "Id", "BoundedContextId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ServiceEnvironments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EnvironmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceEnvironments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServiceEnvironments_RuntimeEnvironments_EnvironmentId",
                        column: x => x.EnvironmentId,
                        principalTable: "RuntimeEnvironments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ServiceEnvironments_ServiceVersions_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "ServiceVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BoundedContextVersions_Key_VersionNumber",
                table: "BoundedContextVersions",
                columns: new[] { "Key", "VersionNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContractOwnerAssignments_BoundedContextId",
                table: "ContractOwnerAssignments",
                column: "BoundedContextId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractOwnerAssignments_CommandVersionId",
                table: "ContractOwnerAssignments",
                column: "CommandVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractOwnerAssignments_ContractType_ContractVersionId",
                table: "ContractOwnerAssignments",
                columns: new[] { "ContractType", "ContractVersionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ContractOwnerAssignments_EventVersionId",
                table: "ContractOwnerAssignments",
                column: "EventVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractOwnerAssignments_ServiceId_BoundedContextId",
                table: "ContractOwnerAssignments",
                columns: new[] { "ServiceId", "BoundedContextId" });

            migrationBuilder.CreateIndex(
                name: "IX_ServiceEnvironments_EnvironmentId",
                table: "ServiceEnvironments",
                column: "EnvironmentId");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceEnvironments_ServiceId_EnvironmentId",
                table: "ServiceEnvironments",
                columns: new[] { "ServiceId", "EnvironmentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ServiceVersions_BoundedContextId_Key_VersionNumber",
                table: "ServiceVersions",
                columns: new[] { "BoundedContextId", "Key", "VersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContractOwnerAssignments");

            migrationBuilder.DropTable(
                name: "ServiceEnvironments");

            migrationBuilder.DropTable(
                name: "ServiceVersions");

            migrationBuilder.DropTable(
                name: "BoundedContextVersions");
        }
    }
}
