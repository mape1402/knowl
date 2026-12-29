using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.ControlPlaneHost.Sample.Migrations
{
    /// <inheritdoc />
    public partial class AddCapabilityRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CapabilityVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    VersionNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    OwnerTeam = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Maturity = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CapabilityVersions", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "CapabilityProviders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CapabilityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CapabilityProviders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CapabilityProviders_CapabilityVersions_CapabilityId",
                        column: x => x.CapabilityId,
                        principalTable: "CapabilityVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CapabilityProviders_ServiceVersions_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "ServiceVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CapabilityProviders_CapabilityId_ServiceId",
                table: "CapabilityProviders",
                columns: new[] { "CapabilityId", "ServiceId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CapabilityProviders_ServiceId",
                table: "CapabilityProviders",
                column: "ServiceId");

            migrationBuilder.CreateIndex(
                name: "IX_CapabilityVersions_Key_VersionNumber",
                table: "CapabilityVersions",
                columns: new[] { "Key", "VersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CapabilityProviders");

            migrationBuilder.DropTable(
                name: "CapabilityVersions");
        }
    }
}
