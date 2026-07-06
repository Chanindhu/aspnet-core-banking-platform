using System.Globalization;
using BankWebApi.Models;
using Microsoft.EntityFrameworkCore;

namespace BankWebApi.Data
{
    public static class Seeder
    {
        public static async Task SeedAsync(AppDbContext db)
        {
            // safety: only seed when empty
            if (await db.UserProfiles.AnyAsync()) return;

            var rnd = new Random(2025);

            // --- realistic source data (AU-flavoured but generic) ---
            string[] firstNames = {
                "Oliver","Noah","Leo","Jack","Lucas","William","Henry","Charlie","James","Archie",
                "Amelia","Olivia","Isla","Charlotte","Mia","Ava","Grace","Chloe","Sophie","Aria",
                "Ethan","Isaac","Harrison","Thomas","Alexander","Samuel","Harper","Zoe","Emily","Lily"
            };
            string[] lastNames = {
                "Smith","Jones","Williams","Brown","Taylor","Wilson","Thompson","White","Martin","Anderson",
                "Harris","Clark","Lewis","Robinson","Walker","Young","King","Wright","Scott","Green"
            };
            string[] streets = {
                "George St","King St","Oxford St","Stirling Hwy","Hay St","Murray St","Queen St",
                "William St","Victoria Ave","Elizabeth St","Churchill Ave","Boundary Rd","High St","Main Rd"
            };
            string[] suburbs = {
                "Perth","Subiaco","Fremantle","Cottesloe","Leederville","Scarborough","Mount Lawley",
                "Claremont","Nedlands","Joondalup","South Perth","Victoria Park"
            };
            string[] emailDomains = { "mail.test", "example.com", "demo.app", "inbox.test" };

            string[] depositNotes = { "payroll", "tax refund", "transfer in", "gift", "cash deposit" };
            string[] withdrawNotes = { "atm", "groceries", "rent", "petrol", "utilities", "takeaway", "uber", "gym" };

            // helpers
            string Pick(string[] arr) => arr[rnd.Next(arr.Length)];
            string PhoneAu()
            {
                // 04xx xxx xxx (simple, realistic AU mobile)
                return $"04{rnd.Next(10, 99)} {rnd.Next(100, 999)} {rnd.Next(100, 999)}";
            }
            string Address()
            {
                var num = rnd.Next(10, 199);
                return $"{num} {Pick(streets)}, {Pick(suburbs)}, WA {rnd.Next(6000, 6999)}";
            }
            string Email(string first, string last, HashSet<string> taken)
            {
                var baseLocal = $"{first}.{last}".ToLowerInvariant();
                var domain = Pick(emailDomains);
                var email = $"{baseLocal}@{domain}";
                var i = 2;
                while (!taken.Add(email))
                {
                    email = $"{baseLocal}{i}@{domain}";
                    i++;
                }
                return email;
            }
            DateTime RandomDateWithinDays(int days)
                => DateTime.UtcNow.AddDays(-rnd.Next(0, days)).AddMinutes(rnd.Next(0, 24 * 60));

            // -------------------
            // 1) Users
            // -------------------
            var takenEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var users = new List<UserProfile>();
            int userCount = 30; // tweak as you like (20–50 good for demos)

            for (int i = 0; i < userCount; i++)
            {
                var first = Pick(firstNames);
                var last = Pick(lastNames);
                users.Add(new UserProfile
                {
                    Name = $"{first} {last}",
                    Email = Email(first, last, takenEmails),
                    Address = Address(),
                    Phone = PhoneAu(),
                    PictureUrl = $"https://i.pravatar.cc/200?img={rnd.Next(1, 70)}", // consistent avatar service
                    PasswordHash = "Pass@123",
                    CreatedAt = RandomDateWithinDays(180)
                });
            }

            db.UserProfiles.AddRange(users);
            await db.SaveChangesAsync();

            // -------------------
            // 2) Accounts
            // -------------------
            var accounts = new List<Account>();
            var accountNos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var u in users)
            {
                var count = rnd.Next(1, 3); // 1–2 accounts per user
                for (int j = 0; j < count; j++)
                {
                    // ensure unique account number
                    string acct;
                    do { acct = "ACCT" + rnd.Next(10000000, 99999999); }
                    while (!accountNos.Add(acct));

                    accounts.Add(new Account
                    {
                        UserId = u.Id,
                        AccountNumber = acct,
                        Balance = 0m,
                        Currency = "AUD",
                        Status = rnd.NextDouble() < 0.95 ? "Active" : "Frozen",
                        CreatedAt = RandomDateWithinDays(150)
                    });
                }
            }

            db.Accounts.AddRange(accounts);
            await db.SaveChangesAsync();

            // -------------------
            // 3) Transactions (atomic consistency simulated)
            //    - 10–50 tx per account
            //    - ~60% deposits
            //    - never let balance go negative
            //    - realistic notes + timestamps
            // -------------------
            var txs = new List<Transaction>();

            foreach (var a in accounts)
            {
                decimal bal = 0m;
                int n = rnd.Next(10, 50);

                for (int k = 0; k < n; k++)
                {
                    bool isDeposit = rnd.NextDouble() < 0.60;

                    // deposits tend to be larger; withdrawals smaller
                    decimal amount = isDeposit
                        ? Math.Round((decimal)rnd.NextDouble() * 1200m + 80m, 2)   // 80–1280
                        : Math.Round((decimal)rnd.NextDouble() * 250m + 10m, 2);   // 10–260

                    // prevent overdraft
                    if (!isDeposit && bal < amount)
                    {
                        // occasionally simulate small overdraft protection by converting to a small deposit
                        if (rnd.NextDouble() < 0.25)
                        {
                            isDeposit = true;
                            amount = Math.Max(50m, amount);
                        }
                        else
                        {
                            // skip this withdrawal and do a small deposit instead
                            isDeposit = true;
                            amount = Math.Round((decimal)rnd.NextDouble() * 300m + 40m, 2);
                        }
                    }

                    bal += isDeposit ? amount : -amount;

                    var note = isDeposit ? Pick(depositNotes) : Pick(withdrawNotes);

                    txs.Add(new Transaction
                    {
                        AccountId = a.Id,
                        Type = isDeposit ? "Deposit" : "Withdraw",
                        Amount = amount,
                        OccurredAt = RandomDateWithinDays(120),
                        Note = note,
                        BalanceAfter = bal
                    });
                }

                a.Balance = bal;
            }

            db.Transactions.AddRange(txs);
            await db.SaveChangesAsync();
        }
    }
}
