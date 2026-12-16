using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <inheritdoc />
    public partial class MenuVideoOriginalsDeleted : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "OriginalKey",
                table: "MenuItemVideos",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(300)",
                oldMaxLength: 300);

            // Unscoped, row-level security shows the worker no video, so this function finds the Restaurants with
            // originals to delete: of videos made from now on, and of those made before. It tells nothing else.
            migrationBuilder.Sql("""
                CREATE FUNCTION khaidai_restaurants_with_spent_menu_video_originals() RETURNS SETOF uuid
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$
                    SELECT DISTINCT "RestaurantId" FROM "MenuItemVideos"
                    WHERE "SizesMadeAt" IS NOT NULL AND "OriginalKey" IS NOT NULL
                $$;

                REVOKE EXECUTE ON FUNCTION khaidai_restaurants_with_spent_menu_video_originals() FROM PUBLIC;
                GRANT EXECUTE ON FUNCTION khaidai_restaurants_with_spent_menu_video_originals() TO khaidai_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP FUNCTION khaidai_restaurants_with_spent_menu_video_originals();");

            // Deleted originals don't come back, and which format they had is forgotten: each row gets a well-formed
            // key that names no file, which deleting the video later passes over.
            migrationBuilder.Sql("""
                UPDATE "MenuItemVideos"
                SET "OriginalKey" = 'restaurants/' || replace("RestaurantId"::text, '-', '')
                    || '/menu-videos/' || replace("Id"::text, '-', '') || '/original.mp4'
                WHERE "OriginalKey" IS NULL;
                """);

            migrationBuilder.AlterColumn<string>(
                name: "OriginalKey",
                table: "MenuItemVideos",
                type: "character varying(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "character varying(300)",
                oldMaxLength: 300,
                oldNullable: true);
        }
    }
}
