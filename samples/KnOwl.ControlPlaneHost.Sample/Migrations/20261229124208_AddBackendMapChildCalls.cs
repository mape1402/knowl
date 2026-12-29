using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace KnOwl.ControlPlaneHost.Sample.Migrations
{
    /// <inheritdoc />
    public partial class AddBackendMapChildCalls : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "BackendMapOrchestrationCalls",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ParentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ChildId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BackendMapOrchestrationCalls", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BackendMapOrchestrationCalls_BackendMapOrchestrationVersions_ChildId",
                        column: x => x.ChildId,
                        principalTable: "BackendMapOrchestrationVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_BackendMapOrchestrationCalls_BackendMapOrchestrationVersions_ParentId",
                        column: x => x.ParentId,
                        principalTable: "BackendMapOrchestrationVersions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BackendMapOrchestrationCalls_ChildId",
                table: "BackendMapOrchestrationCalls",
                column: "ChildId");

            migrationBuilder.CreateIndex(
                name: "IX_BackendMapOrchestrationCalls_ParentId_ChildId",
                table: "BackendMapOrchestrationCalls",
                columns: new[] { "ParentId", "ChildId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BackendMapOrchestrationCalls");
        }
    }
}
