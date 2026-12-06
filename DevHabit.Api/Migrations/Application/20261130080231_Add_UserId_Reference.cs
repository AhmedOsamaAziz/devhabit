#nullable disable

using Microsoft.EntityFrameworkCore.Migrations;

namespace DevHabit.Api.Migrations.Application;

/// <inheritdoc />
public partial class Add_UserId_Reference : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DELETE FROM devhabit.habit_tags;
            DELETE FROM devhabit.habits;
            DELETE FROM devhabit.tags;
            """
        );

        migrationBuilder.DropIndex(
            "ix_tags_name",
            schema: "devhabit",
            table: "tags");

        migrationBuilder.AddColumn<string>(
            "user_id",
            schema: "devhabit",
            table: "tags",
            type: "character varying(500)",
            maxLength: 500,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            "user_id",
            schema: "devhabit",
            table: "habits",
            type: "character varying(500)",
            maxLength: 500,
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateIndex(
            "ix_tags_user_id_name",
            schema: "devhabit",
            table: "tags",
#pragma warning disable CA1861
            columns: new[] { "user_id", "name" },
#pragma warning restore CA1861
            unique: true);

        migrationBuilder.CreateIndex(
            "ix_habits_user_id",
            schema: "devhabit",
            table: "habits",
            column: "user_id");

        migrationBuilder.AddForeignKey(
            "fk_habits_users_user_id",
            schema: "devhabit",
            table: "habits",
            column: "user_id",
            principalSchema: "devhabit",
            principalTable: "users",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            "fk_tags_users_user_id",
            schema: "devhabit",
            table: "tags",
            column: "user_id",
            principalSchema: "devhabit",
            principalTable: "users",
            principalColumn: "id",
            onDelete: ReferentialAction.Cascade);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            "fk_habits_users_user_id",
            schema: "devhabit",
            table: "habits");

        migrationBuilder.DropForeignKey(
            "fk_tags_users_user_id",
            schema: "devhabit",
            table: "tags");

        migrationBuilder.DropIndex(
            "ix_tags_user_id_name",
            schema: "devhabit",
            table: "tags");

        migrationBuilder.DropIndex(
            "ix_habits_user_id",
            schema: "devhabit",
            table: "habits");

        migrationBuilder.DropColumn(
            "user_id",
            schema: "devhabit",
            table: "tags");

        migrationBuilder.DropColumn(
            "user_id",
            schema: "devhabit",
            table: "habits");

        migrationBuilder.CreateIndex(
            "ix_tags_name",
            schema: "devhabit",
            table: "tags",
            column: "name",
            unique: true);
    }
}