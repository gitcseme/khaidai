using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Khaidai.Core.Data.Migrations
{
    /// <summary>
    /// Tenant isolation in the database (ADR 0002). The app works as the <c>khaidai_app</c> role (see
    /// <see cref="RestaurantScopeInterceptor"/>), and row-level security lets that role see and write only
    /// the rows of the Restaurant its connection works for. The database owner, who runs migrations and owns
    /// the lookup functions, isn't subject to the policies.
    /// </summary>
    public partial class TenantIsolation : Migration
    {
        /// <summary>Every table whose rows belong to one Restaurant.</summary>
        private static readonly string[] RestaurantOwnedTables =
        [
            "Tables", "MenuItems", "Orders", "Rounds", "RoundLine", "StaffMembers", "StaffSessions",
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "RestaurantId",
                table: "StaffSessions",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "RestaurantId",
                table: "RoundLine",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            // Rows that exist already take their Restaurant from their Round or their Staff member.
            migrationBuilder.Sql("""
                UPDATE "RoundLine" AS l SET "RestaurantId" = r."RestaurantId"
                FROM "Rounds" AS r WHERE l."RoundId" = r."Id";

                UPDATE "StaffSessions" AS s SET "RestaurantId" = m."RestaurantId"
                FROM "StaffMembers" AS m WHERE s."StaffMemberId" = m."Id";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_StaffSessions_RestaurantId",
                table: "StaffSessions",
                column: "RestaurantId");

            migrationBuilder.CreateIndex(
                name: "IX_RoundLine_RestaurantId",
                table: "RoundLine",
                column: "RestaurantId");

            migrationBuilder.AddForeignKey(
                name: "FK_RoundLine_Restaurants_RestaurantId",
                table: "RoundLine",
                column: "RestaurantId",
                principalTable: "Restaurants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_StaffSessions_Restaurants_RestaurantId",
                table: "StaffSessions",
                column: "RestaurantId",
                principalTable: "Restaurants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            // The role the app works as: it may read and write every table, but row-level security below
            // narrows Restaurant-owned tables to one Restaurant. Roles are shared by every database on the
            // server, so it may exist already. Whoever runs migrations must be able to switch to it.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = 'khaidai_app') THEN
                        CREATE ROLE khaidai_app NOLOGIN;
                    END IF;
                END
                $$;

                GRANT khaidai_app TO CURRENT_USER;
                GRANT USAGE ON SCHEMA public TO khaidai_app;
                GRANT SELECT, INSERT, UPDATE, DELETE ON ALL TABLES IN SCHEMA public TO khaidai_app;
                REVOKE ALL ON "__EFMigrationsHistory" FROM khaidai_app;
                ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO khaidai_app;
                """);

            // The Restaurant a connection works for; none (so no rows at all) until it says.
            migrationBuilder.Sql("""
                CREATE FUNCTION khaidai_current_restaurant() RETURNS uuid
                LANGUAGE sql STABLE
                AS $$ SELECT NULLIF(current_setting('khaidai.restaurant_id', true), '')::uuid $$;
                """);

            foreach (var table in RestaurantOwnedTables)
            {
                migrationBuilder.Sql($"""
                    ALTER TABLE "{table}" ENABLE ROW LEVEL SECURITY;

                    CREATE POLICY restaurant_isolation ON "{table}" TO khaidai_app
                    USING ("RestaurantId" = khaidai_current_restaurant())
                    WITH CHECK ("RestaurantId" = khaidai_current_restaurant());
                    """);
            }

            // Some requests only say which Restaurant they are for through a Table key, a phone number or a
            // session token. These functions run as the owner, so they see across Restaurants to find it,
            // and they return the Restaurant's id only.
            migrationBuilder.Sql("""
                CREATE FUNCTION khaidai_restaurant_of_table(table_key text) RETURNS uuid
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$ SELECT "RestaurantId" FROM "Tables" WHERE "Key" = table_key $$;

                CREATE FUNCTION khaidai_restaurant_of_staff(phone text) RETURNS uuid
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$ SELECT "RestaurantId" FROM "StaffMembers" WHERE "Phone" = phone $$;

                CREATE FUNCTION khaidai_restaurant_of_staff_session(token_hash text) RETURNS uuid
                LANGUAGE sql STABLE SECURITY DEFINER SET search_path = public
                AS $$ SELECT "RestaurantId" FROM "StaffSessions" WHERE "TokenHash" = token_hash $$;

                REVOKE EXECUTE ON FUNCTION
                    khaidai_restaurant_of_table(text),
                    khaidai_restaurant_of_staff(text),
                    khaidai_restaurant_of_staff_session(text)
                FROM PUBLIC;

                GRANT EXECUTE ON FUNCTION
                    khaidai_restaurant_of_table(text),
                    khaidai_restaurant_of_staff(text),
                    khaidai_restaurant_of_staff_session(text)
                TO khaidai_app;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP FUNCTION khaidai_restaurant_of_staff_session(text);
                DROP FUNCTION khaidai_restaurant_of_staff(text);
                DROP FUNCTION khaidai_restaurant_of_table(text);
                """);

            foreach (var table in RestaurantOwnedTables)
            {
                migrationBuilder.Sql($"""
                    DROP POLICY restaurant_isolation ON "{table}";
                    ALTER TABLE "{table}" DISABLE ROW LEVEL SECURITY;
                    """);
            }

            migrationBuilder.Sql("""
                DROP FUNCTION khaidai_current_restaurant();
                ALTER DEFAULT PRIVILEGES IN SCHEMA public REVOKE SELECT, INSERT, UPDATE, DELETE ON TABLES FROM khaidai_app;
                REVOKE ALL ON ALL TABLES IN SCHEMA public FROM khaidai_app;
                REVOKE USAGE ON SCHEMA public FROM khaidai_app;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_RoundLine_Restaurants_RestaurantId",
                table: "RoundLine");

            migrationBuilder.DropForeignKey(
                name: "FK_StaffSessions_Restaurants_RestaurantId",
                table: "StaffSessions");

            migrationBuilder.DropIndex(
                name: "IX_StaffSessions_RestaurantId",
                table: "StaffSessions");

            migrationBuilder.DropIndex(
                name: "IX_RoundLine_RestaurantId",
                table: "RoundLine");

            migrationBuilder.DropColumn(
                name: "RestaurantId",
                table: "StaffSessions");

            migrationBuilder.DropColumn(
                name: "RestaurantId",
                table: "RoundLine");
        }
    }
}
