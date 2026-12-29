using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LiveChat.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDefaultChatSettingsAndFixAttachmentDuration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "ChatSettings",
                columns: new[] { "Id", "MaxUserChatDurationMinutes", "MaxUserMessageLength", "UpdatedAt", "UpdatedByAdminId" },
                values: new object[] { 1, 30, 1000, new DateTime(2026, 12, 29, 0, 0, 0, 0, DateTimeKind.Utc), null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ChatSettings",
                keyColumn: "Id",
                keyValue: 1);
        }
    }
}
