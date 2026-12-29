using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.ControlPlaneHost.Sample.Migrations
{
    /// <inheritdoc />
    public partial class AddApiOperationRegistry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ApiOperationVersions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ServiceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Key = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    VersionNumber = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Transport = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    HttpMethod = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    HttpPath = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    Rpc = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    RequestContractJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ResponseContractJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    AuthenticationRequirementsJson = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApiOperationVersions", x => x.Id);
                    table.CheckConstraint("CK_ApiOperationVersions_Transport", "([Transport] = 'http' AND [HttpMethod] IS NOT NULL AND [HttpPath] IS NOT NULL AND [Rpc] IS NULL) OR ([Transport] = 'grpc' AND [HttpMethod] IS NULL AND [HttpPath] IS NULL AND [Rpc] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_ApiOperationVersions_ServiceVersions_ServiceId",
                        column: x => x.ServiceId,
                        principalTable: "ServiceVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ApiOperationVersions_ServiceId_Key_VersionNumber",
                table: "ApiOperationVersions",
                columns: new[] { "ServiceId", "Key", "VersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ApiOperationVersions");
        }
    }
}
