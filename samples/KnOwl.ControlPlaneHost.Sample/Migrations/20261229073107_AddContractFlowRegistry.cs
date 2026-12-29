using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.ControlPlaneHost.Sample.Migrations
{
    /// <inheritdoc />
    public partial class AddContractFlowRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ContractFlowParticipants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContractType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ContractVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CommandVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Role = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrchestrationKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    OrchestrationVersion = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractFlowParticipants", x => x.Id);
                    table.CheckConstraint("CK_ContractFlowParticipants_Contract", "([ContractType] = 'Event' AND [EventVersionId] IS NOT NULL AND [EventVersionId] = [ContractVersionId] AND [CommandVersionId] IS NULL) OR ([ContractType] = 'Command' AND [CommandVersionId] IS NOT NULL AND [CommandVersionId] = [ContractVersionId] AND [EventVersionId] IS NULL)");
                    table.CheckConstraint("CK_ContractFlowParticipants_Participant", "([Role] IN ('Producer', 'ServiceConsumer') AND [ServiceId] IS NOT NULL AND [OrchestrationKey] IS NULL AND [OrchestrationVersion] IS NULL) OR ([Role] = 'OrchestrationConsumer' AND [ServiceId] IS NULL AND [OrchestrationKey] IS NOT NULL AND [OrchestrationVersion] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ContractFlowParticipants_CommandVersions_CommandVersionId",
                        column: x => x.CommandVersionId,
                        principalTable: "CommandVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractFlowParticipants_EventVersions_EventVersionId",
                        column: x => x.EventVersionId,
                        principalTable: "EventVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ContractFlowParticipants_ServiceVersions_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "ServiceVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContractFlowParticipants_CommandVersionId",
                table: "ContractFlowParticipants",
                column: "CommandVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractFlowParticipants_ContractType_ContractVersionId",
                table: "ContractFlowParticipants",
                columns: new[] { "ContractType", "ContractVersionId" },
                unique: true,
                filter: "[Role] = 'Producer'");

            migrationBuilder.CreateIndex(
                name: "IX_ContractFlowParticipants_ContractType_ContractVersionId_OrchestrationKey_OrchestrationVersion",
                table: "ContractFlowParticipants",
                columns: new[] { "ContractType", "ContractVersionId", "OrchestrationKey", "OrchestrationVersion" },
                unique: true,
                filter: "[Role] = 'OrchestrationConsumer'");

            migrationBuilder.CreateIndex(
                name: "IX_ContractFlowParticipants_ContractType_ContractVersionId_ServiceId",
                table: "ContractFlowParticipants",
                columns: new[] { "ContractType", "ContractVersionId", "ServiceId" },
                unique: true,
                filter: "[Role] = 'ServiceConsumer'");

            migrationBuilder.CreateIndex(
                name: "IX_ContractFlowParticipants_EventVersionId",
                table: "ContractFlowParticipants",
                column: "EventVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_ContractFlowParticipants_ServiceId",
                table: "ContractFlowParticipants",
                column: "ServiceId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContractFlowParticipants");
        }
    }
}
