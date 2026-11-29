using CampusFind.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CampusFind.Data
{
    public class ApplicationDbContext
        : IdentityDbContext<ApplicationUser>
    {
        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options)
            : base(options) { }

        public DbSet<Item> Items { get; set; }
        public DbSet<ItemClaim> ItemClaims { get; set; }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);

            builder.Entity<ApplicationUser>()
                .HasIndex(u => u.RegistrationNumber)
                .IsUnique();

            builder.Entity<Item>()
                .HasOne(i => i.Owner)
                .WithMany()
                .HasForeignKey(i => i.OwnerId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<ItemClaim>()
                .HasOne(c => c.Item)
                .WithMany()
                .HasForeignKey(c => c.ItemId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<ItemClaim>()
                .HasOne(c => c.Claimant)
                .WithMany()
                .HasForeignKey(c => c.ClaimantId)
                .OnDelete(DeleteBehavior.Restrict);

            builder.Entity<ItemClaim>()
                .HasIndex(c => new { c.ItemId, c.ClaimantId })
                .IsUnique();

            builder.Entity<ItemClaim>()
                .HasIndex(c => c.ItemId)
                .IsUnique()
                .HasFilter(Database.IsNpgsql()
                    ? "\"Status\" = 'Approved'"
                    : "[Status] = 'Approved'");
        }
    }
}