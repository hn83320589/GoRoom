using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GoRoom.Server.Data.Migrations;

/// <inheritdoc />
public partial class _20261227130340_Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Users",
            columns: table => new
            {
                Id = table.Column<int>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                UserName = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                DisplayName = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                PasswordHash = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
            });

        migrationBuilder.CreateTable(
            name: "Games",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "TEXT", nullable: false),
                BlackUserId = table.Column<int>(type: "INTEGER", nullable: false),
                WhiteUserId = table.Column<int>(type: "INTEGER", nullable: false),
                BoardSize = table.Column<int>(type: "INTEGER", nullable: false),
                Handicap = table.Column<int>(type: "INTEGER", nullable: false),
                MainTime = table.Column<TimeSpan>(type: "TEXT", nullable: false),
                Periods = table.Column<int>(type: "INTEGER", nullable: false),
                PeriodTime = table.Column<TimeSpan>(type: "TEXT", nullable: false),
                StartedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                EndedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                Phase = table.Column<string>(type: "TEXT", maxLength: 16, nullable: false),
                Revision = table.Column<long>(type: "INTEGER", nullable: false),
                TurnId = table.Column<long>(type: "INTEGER", nullable: false),
                ResumedAtMove = table.Column<int>(type: "INTEGER", nullable: false),
                TurnElapsed = table.Column<TimeSpan>(type: "TEXT", nullable: false),
                BlackMainLeft = table.Column<TimeSpan>(type: "TEXT", nullable: false),
                BlackPeriodsLeft = table.Column<int>(type: "INTEGER", nullable: false),
                BlackDisconnected = table.Column<TimeSpan>(type: "TEXT", nullable: true),
                WhiteMainLeft = table.Column<TimeSpan>(type: "TEXT", nullable: false),
                WhitePeriodsLeft = table.Column<int>(type: "INTEGER", nullable: false),
                WhiteDisconnected = table.Column<TimeSpan>(type: "TEXT", nullable: true),
                MarksVersion = table.Column<long>(type: "INTEGER", nullable: false),
                DeadStones = table.Column<string>(type: "TEXT", nullable: false),
                BlackConfirmed = table.Column<bool>(type: "INTEGER", nullable: false),
                WhiteConfirmed = table.Column<bool>(type: "INTEGER", nullable: false),
                PendingUndoBy = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                BlackUndoTurn = table.Column<long>(type: "INTEGER", nullable: true),
                WhiteUndoTurn = table.Column<long>(type: "INTEGER", nullable: true),
                Winner = table.Column<string>(type: "TEXT", maxLength: 8, nullable: true),
                EndReason = table.Column<string>(type: "TEXT", maxLength: 16, nullable: true),
                Margin = table.Column<decimal>(type: "TEXT", nullable: true),
                BlackArea = table.Column<int>(type: "INTEGER", nullable: true),
                WhiteArea = table.Column<int>(type: "INTEGER", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Games", x => x.Id);
                table.ForeignKey(
                    name: "FK_Games_Users_BlackUserId",
                    column: x => x.BlackUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_Games_Users_WhiteUserId",
                    column: x => x.WhiteUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Moves",
            columns: table => new
            {
                GameId = table.Column<Guid>(type: "TEXT", nullable: false),
                Number = table.Column<int>(type: "INTEGER", nullable: false),
                Color = table.Column<string>(type: "TEXT", maxLength: 8, nullable: false),
                Point = table.Column<int>(type: "INTEGER", nullable: true),
                Captured = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Moves", x => new { x.GameId, x.Number });
                table.ForeignKey(
                    name: "FK_Moves_Games_GameId",
                    column: x => x.GameId,
                    principalTable: "Games",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "ProcessedRequests",
            columns: table => new
            {
                GameId = table.Column<Guid>(type: "TEXT", nullable: false),
                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                RequestId = table.Column<Guid>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProcessedRequests", x => new { x.GameId, x.UserId, x.RequestId });
                table.ForeignKey(
                    name: "FK_ProcessedRequests_Games_GameId",
                    column: x => x.GameId,
                    principalTable: "Games",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_Games_BlackUserId",
            table: "Games",
            column: "BlackUserId");

        migrationBuilder.CreateIndex(
            name: "IX_Games_EndedAt",
            table: "Games",
            column: "EndedAt");

        migrationBuilder.CreateIndex(
            name: "IX_Games_Phase",
            table: "Games",
            column: "Phase");

        migrationBuilder.CreateIndex(
            name: "IX_Games_WhiteUserId",
            table: "Games",
            column: "WhiteUserId");

        migrationBuilder.CreateIndex(
            name: "IX_Users_UserName",
            table: "Users",
            column: "UserName",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "Moves");

        migrationBuilder.DropTable(
            name: "ProcessedRequests");

        migrationBuilder.DropTable(
            name: "Games");

        migrationBuilder.DropTable(
            name: "Users");
    }
}
