using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DeepWeb.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class SiteSetupThemesApiBlocks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ActiveThemeKey",
                table: "SiteSettings",
                type: "TEXT",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsSetupCompleted",
                table: "SiteSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "LogoPath",
                table: "SiteSettings",
                type: "TEXT",
                maxLength: 260,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SetupCompletedAt",
                table: "SiteSettings",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ApiBlocks",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Title = table.Column<string>(type: "TEXT", maxLength: 120, nullable: true),
                    HandlerKey = table.Column<string>(type: "TEXT", maxLength: 50, nullable: false),
                    EndpointUrl = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    AuthHeaderName = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    AuthHeaderValue = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    Template = table.Column<string>(type: "TEXT", maxLength: 8000, nullable: true),
                    Placement = table.Column<int>(type: "INTEGER", nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false),
                    CacheSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                    RefreshSeconds = table.Column<int>(type: "INTEGER", nullable: false),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApiBlocks", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Themes",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Key = table.Column<string>(type: "TEXT", maxLength: 60, nullable: false),
                    Name = table.Column<string>(type: "TEXT", maxLength: 100, nullable: false),
                    Version = table.Column<string>(type: "TEXT", maxLength: 20, nullable: false),
                    Author = table.Column<string>(type: "TEXT", maxLength: 100, nullable: true),
                    Description = table.Column<string>(type: "TEXT", maxLength: 500, nullable: true),
                    LightVariablesJson = table.Column<string>(type: "TEXT", maxLength: 8000, nullable: false),
                    DarkVariablesJson = table.Column<string>(type: "TEXT", maxLength: 8000, nullable: false),
                    HasStylesheet = table.Column<bool>(type: "INTEGER", nullable: false),
                    PreviewPath = table.Column<string>(type: "TEXT", maxLength: 260, nullable: true),
                    Source = table.Column<int>(type: "INTEGER", nullable: false),
                    InstalledAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Themes", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ApiBlocks_Placement_SortOrder",
                table: "ApiBlocks",
                columns: new[] { "Placement", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_Themes_Key",
                table: "Themes",
                column: "Key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ApiBlocks");

            migrationBuilder.DropTable(
                name: "Themes");

            migrationBuilder.DropColumn(
                name: "ActiveThemeKey",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "IsSetupCompleted",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "LogoPath",
                table: "SiteSettings");

            migrationBuilder.DropColumn(
                name: "SetupCompletedAt",
                table: "SiteSettings");
        }
    }
}
