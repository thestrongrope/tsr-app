using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tsr.Content.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddLatestVideos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "latest_videos",
                schema: "content",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    channel_id = table.Column<string>(type: "citext", maxLength: 100, nullable: false),
                    videos = table.Column<string>(type: "jsonb", nullable: false),
                    saved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_latest_videos", x => x.id);
                    table.CheckConstraint("ck_latest_videos_channel_id_length", "char_length(\"channel_id\") <= 100");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "latest_videos",
                schema: "content");
        }
    }
}
