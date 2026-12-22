using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NomNomzBot.Infrastructure.Platform.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCurrencyAccountUniqueWallet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CurrencyAccounts_BroadcasterId_ViewerUserId",
                table: "CurrencyAccounts"
            );

            // Merge duplicate active wallets BEFORE the unique index is created, or CreateIndex would fail.
            // Keep the oldest wallet per (channel, viewer), add the others' totals to it, point every row
            // that names a duplicate at the kept wallet, then soft-delete the duplicates (no hard delete).
            migrationBuilder.Sql(
                """
                CREATE TEMP TABLE "WalletMerge" AS
                SELECT a."Id" AS "DupId",
                       (SELECT k."Id" FROM "CurrencyAccounts" k
                        WHERE k."DeletedAt" IS NULL
                          AND k."BroadcasterId" = a."BroadcasterId"
                          AND k."ViewerUserId" = a."ViewerUserId"
                        ORDER BY k."CreatedAt", k."Id" LIMIT 1) AS "KeepId"
                FROM "CurrencyAccounts" a
                WHERE a."DeletedAt" IS NULL;
                """
            );
            migrationBuilder.Sql("""DELETE FROM "WalletMerge" WHERE "DupId" = "KeepId";""");
            migrationBuilder.Sql(
                """
                UPDATE "CurrencyAccounts" SET
                    "Balance" = "Balance" + COALESCE((SELECT SUM(d."Balance") FROM "CurrencyAccounts" d
                        JOIN "WalletMerge" m ON m."DupId" = d."Id" WHERE m."KeepId" = "CurrencyAccounts"."Id"), 0),
                    "LifetimeEarned" = "LifetimeEarned" + COALESCE((SELECT SUM(d."LifetimeEarned") FROM "CurrencyAccounts" d
                        JOIN "WalletMerge" m ON m."DupId" = d."Id" WHERE m."KeepId" = "CurrencyAccounts"."Id"), 0),
                    "LifetimeSpent" = "LifetimeSpent" + COALESCE((SELECT SUM(d."LifetimeSpent") FROM "CurrencyAccounts" d
                        JOIN "WalletMerge" m ON m."DupId" = d."Id" WHERE m."KeepId" = "CurrencyAccounts"."Id"), 0),
                    "LastAppliedStreamPosition" = GREATEST("LastAppliedStreamPosition", COALESCE((SELECT MAX(d."LastAppliedStreamPosition") FROM "CurrencyAccounts" d
                        JOIN "WalletMerge" m ON m."DupId" = d."Id" WHERE m."KeepId" = "CurrencyAccounts"."Id"), 0)),
                    "IsFrozen" = "IsFrozen" OR EXISTS(SELECT 1 FROM "CurrencyAccounts" d
                        JOIN "WalletMerge" m ON m."DupId" = d."Id" WHERE m."KeepId" = "CurrencyAccounts"."Id" AND d."IsFrozen")
                WHERE "Id" IN (SELECT "KeepId" FROM "WalletMerge");
                """
            );
            migrationBuilder.Sql(
                """UPDATE "CurrencyLedgerEntries" SET "AccountId" = (SELECT m."KeepId" FROM "WalletMerge" m WHERE m."DupId" = "AccountId") WHERE "AccountId" IN (SELECT "DupId" FROM "WalletMerge");"""
            );
            migrationBuilder.Sql(
                """UPDATE "CatalogPurchases" SET "BuyerAccountId" = (SELECT m."KeepId" FROM "WalletMerge" m WHERE m."DupId" = "BuyerAccountId") WHERE "BuyerAccountId" IN (SELECT "DupId" FROM "WalletMerge");"""
            );
            migrationBuilder.Sql(
                """UPDATE "GamePlays" SET "PlayerAccountId" = (SELECT m."KeepId" FROM "WalletMerge" m WHERE m."DupId" = "PlayerAccountId") WHERE "PlayerAccountId" IN (SELECT "DupId" FROM "WalletMerge");"""
            );
            migrationBuilder.Sql(
                """UPDATE "JarContributions" SET "ContributorAccountId" = (SELECT m."KeepId" FROM "WalletMerge" m WHERE m."DupId" = "ContributorAccountId") WHERE "ContributorAccountId" IN (SELECT "DupId" FROM "WalletMerge");"""
            );
            migrationBuilder.Sql(
                """UPDATE "LeaderboardSnapshots" SET "SubjectAccountId" = (SELECT m."KeepId" FROM "WalletMerge" m WHERE m."DupId" = "SubjectAccountId") WHERE "SubjectAccountId" IN (SELECT "DupId" FROM "WalletMerge");"""
            );
            migrationBuilder.Sql(
                """UPDATE "CurrencyAccounts" SET "DeletedAt" = CURRENT_TIMESTAMP WHERE "Id" IN (SELECT "DupId" FROM "WalletMerge");"""
            );
            migrationBuilder.Sql("""DROP TABLE "WalletMerge";""");

            migrationBuilder.CreateIndex(
                name: "IX_CurrencyAccounts_BroadcasterId_ViewerUserId",
                table: "CurrencyAccounts",
                columns: new[] { "BroadcasterId", "ViewerUserId" },
                unique: true,
                filter: "\"DeletedAt\" IS NULL"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CurrencyAccounts_BroadcasterId_ViewerUserId",
                table: "CurrencyAccounts"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CurrencyAccounts_BroadcasterId_ViewerUserId",
                table: "CurrencyAccounts",
                columns: new[] { "BroadcasterId", "ViewerUserId" }
            );
        }
    }
}
