using BankWebApi.Models;
using Microsoft.EntityFrameworkCore;

namespace BankWebApi.Data
{
    // .NET 6 (C# 10) standard constructor
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<UserProfile> UserProfiles { get; set; } = null!;
        public DbSet<Account> Accounts { get; set; } = null!;
        public DbSet<Transaction> Transactions { get; set; } = null!;
        public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // -------- UserProfile --------
            modelBuilder.Entity<UserProfile>(b =>
            {
                // Unique email
                b.HasIndex(u => u.Email).IsUnique();

                // Defaults
                b.Property(u => u.Role).HasDefaultValue("User");
                b.Property(u => u.Status).HasDefaultValue("Active");
                b.Property(u => u.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");

                // e.g., b.Property(u => u.Role).HasMaxLength(20);
            });

            // -------- Account --------
            modelBuilder.Entity<Account>(b =>
            {
                // Unique account number
                b.HasIndex(a => a.AccountNumber).IsUnique();

                // FK: Account.UserId -> UserProfile.Id
                b.HasOne(a => a.User)
                 .WithMany()
                 .HasForeignKey(a => a.UserId)
                 .OnDelete(DeleteBehavior.Cascade);

                // Default created timestamp
                b.Property(a => a.CreatedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            });

            // -------- Transaction --------
            modelBuilder.Entity<Transaction>(b =>
            {
                b.HasOne(t => t.Account)
                 .WithMany()
                 .HasForeignKey(t => t.AccountId)
                 .OnDelete(DeleteBehavior.Cascade);

                b.Property(t => t.OccurredAt).HasDefaultValueSql("CURRENT_TIMESTAMP");
            });

            // -------- AuditLog --------
            modelBuilder.Entity<AuditLog>(b =>
            {
                // useful limits + indexes for querying
                b.Property(a => a.Action).HasMaxLength(50);
                b.Property(a => a.Entity).HasMaxLength(50);
                b.Property(a => a.PerformedAt).HasDefaultValueSql("CURRENT_TIMESTAMP");

                b.HasIndex(a => a.PerformedAt);
                b.HasIndex(a => new { a.Entity, a.EntityId });
            });
        }
    }
}
