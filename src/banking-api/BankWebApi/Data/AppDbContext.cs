using BankWebApi.Models;
using Microsoft.EntityFrameworkCore;

namespace BankWebApi.Data
{
    // NET 6 (C# 10) classic constructor (no primary constructors)
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<UserProfile> UserProfiles { get; set; } = null!;
        public DbSet<Account> Accounts { get; set; } = null!;
        public DbSet<Transaction> Transactions { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Unique constraints
            modelBuilder.Entity<UserProfile>()
                .HasIndex(u => u.Email)
                .IsUnique();

            modelBuilder.Entity<Account>()
                .HasIndex(a => a.AccountNumber)
                .IsUnique();

            // Relationships
            modelBuilder.Entity<Account>()
                .HasOne(a => a.User)
                .WithMany() // you can add ICollection<Account> on User later
                .HasForeignKey(a => a.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            modelBuilder.Entity<Transaction>()
                .HasOne(t => t.Account)
                .WithMany() // you can add ICollection<Transaction> on Account later
                .HasForeignKey(t => t.AccountId)
                .OnDelete(DeleteBehavior.Cascade);

            // Default timestamps (SQLite current timestamp)
            modelBuilder.Entity<UserProfile>()
                .Property(u => u.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");

            modelBuilder.Entity<Account>()
                .Property(a => a.CreatedAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");

            modelBuilder.Entity<Transaction>()
                .Property(t => t.OccurredAt)
                .HasDefaultValueSql("CURRENT_TIMESTAMP");
        }
    }
}
