using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.ControlPlaneHost.Sample.Migrations
{
    /// <inheritdoc />
    public partial class AddMessagingInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MessagingEndpointVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    VersionNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Role = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ChannelKind = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    ChannelName = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    ContractType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    ContractVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CommandVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ContractKey = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    ContractVersion = table.Column<string>(type: "nvarchar(13)", maxLength: 13, nullable: false),
                    DeliverySemantics = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MessagingEndpointVersions", x => x.Id);
                    table.CheckConstraint("CK_MessagingEndpointVersions_ChannelKind", "[ChannelKind] IN ('topic', 'queue')");
                    table.CheckConstraint("CK_MessagingEndpointVersions_Contract", "([ContractType] = 'Event' AND [EventVersionId] IS NOT NULL AND [EventVersionId] = [ContractVersionId] AND [CommandVersionId] IS NULL) OR ([ContractType] = 'Command' AND [CommandVersionId] IS NOT NULL AND [CommandVersionId] = [ContractVersionId] AND [EventVersionId] IS NULL)");
                    table.CheckConstraint("CK_MessagingEndpointVersions_Role", "[Role] IN ('producer', 'consumer')");
                    table.ForeignKey(
                        name: "FK_MessagingEndpointVersions_CommandVersions_CommandVersionId",
                        column: x => x.CommandVersionId,
                        principalTable: "CommandVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MessagingEndpointVersions_EventVersions_EventVersionId",
                        column: x => x.EventVersionId,
                        principalTable: "EventVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MessagingEndpointVersions_ServiceVersions_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "ServiceVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MessagingEndpointVersions_CommandVersionId",
                table: "MessagingEndpointVersions",
                column: "CommandVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_MessagingEndpointVersions_EventVersionId",
                table: "MessagingEndpointVersions",
                column: "EventVersionId");

            migrationBuilder.CreateIndex(
                name: "IX_MessagingEndpointVersions_ServiceId_Key_VersionNumber",
                table: "MessagingEndpointVersions",
                columns: new[] { "ServiceId", "Key", "VersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MessagingEndpointVersions");
        }
    }
}
