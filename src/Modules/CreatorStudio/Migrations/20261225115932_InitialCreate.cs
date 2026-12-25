using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ModForge.Modules.CreatorStudio.Migrations
{
    /// <inheritdoc />
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "co_author_invites",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ModId = table.Column<Guid>(type: "TEXT", nullable: false),
                    InviterUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    InviteeUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    CanEditPage = table.Column<bool>(type: "INTEGER", nullable: false),
                    CanUploadFiles = table.Column<bool>(type: "INTEGER", nullable: false),
                    CanManageBugs = table.Column<bool>(type: "INTEGER", nullable: false),
                    CanViewStats = table.Column<bool>(type: "INTEGER", nullable: false),
                    IsAccepted = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_co_author_invites", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "scheduled_publications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "TEXT", nullable: false),
                    ModId = table.Column<Guid>(type: "TEXT", nullable: false),
                    RequestedByUserId = table.Column<Guid>(type: "TEXT", nullable: false),
                    PublishAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    IsExecuted = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false),
                    UpdatedAtUtc = table.Column<long>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_scheduled_publications", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_co_author_invites_ModId_InviteeUserId",
                table: "co_author_invites",
                columns: new[] { "ModId", "InviteeUserId" });

            migrationBuilder.CreateIndex(
                name: "IX_scheduled_publications_IsExecuted_PublishAtUtc",
                table: "scheduled_publications",
                columns: new[] { "IsExecuted", "PublishAtUtc" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "co_author_invites");

            migrationBuilder.DropTable(
                name: "scheduled_publications");
        }
    }
}
