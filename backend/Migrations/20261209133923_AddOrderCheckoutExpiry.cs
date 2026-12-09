using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Eden_Relics_BE.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderCheckoutExpiry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CheckoutExpiresAtUtc",
                table: "Orders",
                type: "timestamp with time zone",
                nullable: true);

            // Checkouts opened before this change ran Stripe's default 24-hour payment page.
            migrationBuilder.Sql(
                "UPDATE \"Orders\" SET \"CheckoutExpiresAtUtc\" = \"CreatedAtUtc\" + interval '24 hours' " +
                "WHERE \"Status\" = 'Pending' AND \"StripeSessionId\" IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CheckoutExpiresAtUtc",
                table: "Orders");
        }
    }
}
