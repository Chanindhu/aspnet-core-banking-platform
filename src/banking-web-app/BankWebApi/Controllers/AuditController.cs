using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using BankWebApi.Data;
using BankWebApi.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BankWebApi.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuditController : ControllerBase
    {
        private readonly AppDbContext _db;
        public AuditController(AppDbContext db) { _db = db; }

        public record AuditDto
        {
            public int Id { get; init; }
            public string Action { get; init; } = "";
            public string? Details { get; init; }
            public DateTime PerformedAt { get; init; }
            public int? PerformedByUserId { get; init; }
            public string? PerformedByName { get; init; }
            public int? TargetUserId { get; init; }
            public string? TargetUserName { get; init; }
            public string? TargetAccountNumber { get; init; }
        }

        // GET /api/audit?from=&to=&who=&take=
        [HttpGet]
        public async Task<ActionResult<IEnumerable<AuditDto>>> Get(
            [FromQuery] DateTime? from,
            [FromQuery] DateTime? to,
            [FromQuery] string? who,
            [FromQuery] int? take)
        {
            // 1) Start as IQueryable; add ordering right before Take()
            IQueryable<AuditLog> baseQuery = _db.AuditLogs.AsNoTracking()
                .Where(a => !from.HasValue || a.PerformedAt >= from.Value)
                .Where(a => !to.HasValue || a.PerformedAt <= to.Value);

            var ordered = baseQuery.OrderByDescending(a => a.PerformedAt);
            if (take.HasValue && take.Value > 0)
                ordered = ordered.Take(take.Value).OrderByDescending(a => a.PerformedAt); // keep newest first after take

            var rows = await ordered.ToListAsync();
            if (rows.Count == 0) return Ok(Array.Empty<AuditDto>());

            // 2) Collect ids to resolve
            var performerIds = rows.Where(r => r.PerformedByUserId.HasValue)
                                   .Select(r => r.PerformedByUserId!.Value)
                                   .ToHashSet();

            var targetUserIds = rows.Where(r => r.Entity == "UserProfile" && r.EntityId.HasValue)
                                    .Select(r => r.EntityId!.Value)
                                    .ToHashSet();

            var accountIds = rows.Where(r => r.Entity == "Account" && r.EntityId.HasValue)
                                 .Select(r => r.EntityId!.Value)
                                 .ToHashSet();

            // 3) Resolve names/accounts via simple queries
            var usersById = await _db.UserProfiles.AsNoTracking()
                .Where(u => performerIds.Contains(u.Id) || targetUserIds.Contains(u.Id))
                .Select(u => new { u.Id, Name = string.IsNullOrWhiteSpace(u.Name) ? u.Email : u.Name })
                .ToDictionaryAsync(x => x.Id, x => x.Name);

            var accounts = await _db.Accounts.AsNoTracking()
                .Where(ac => accountIds.Contains(ac.Id))
                .Select(ac => new { ac.Id, ac.AccountNumber, ac.UserId })
                .ToListAsync();

            var acctNoById = accounts.ToDictionary(a => a.Id, a => a.AccountNumber);

            var ownerNameByAcctId = await (
                from ac in _db.Accounts.AsNoTracking()
                join u in _db.UserProfiles.AsNoTracking() on ac.UserId equals u.Id
                where accountIds.Contains(ac.Id)
                select new { ac.Id, OwnerName = string.IsNullOrWhiteSpace(u.Name) ? u.Email : u.Name }
            ).ToDictionaryAsync(x => x.Id, x => x.OwnerName);

            // 4) Shape DTOs
            var shaped = new List<AuditDto>(rows.Count);
            foreach (var r in rows)
            {
                string? byName;
                if (r.PerformedByUserId.HasValue)
                {
                    usersById.TryGetValue(r.PerformedByUserId.Value, out byName);
                    byName ??= $"User #{r.PerformedByUserId.Value}";
                }
                else byName = "System";

                int? targetUserId = null;
                string? targetUserName = null;
                string? targetAcctNo = null;

                if (string.Equals(r.Entity, "UserProfile", StringComparison.OrdinalIgnoreCase) && r.EntityId.HasValue)
                {
                    targetUserId = r.EntityId.Value;
                    usersById.TryGetValue(targetUserId.Value, out targetUserName);
                }
                else if (string.Equals(r.Entity, "Account", StringComparison.OrdinalIgnoreCase) && r.EntityId.HasValue)
                {
                    var acctId = r.EntityId.Value;
                    acctNoById.TryGetValue(acctId, out targetAcctNo);
                    ownerNameByAcctId.TryGetValue(acctId, out targetUserName);
                }

                shaped.Add(new AuditDto
                {
                    Id = r.Id,
                    Action = r.Action,
                    Details = r.Details,
                    PerformedAt = r.PerformedAt,
                    PerformedByUserId = r.PerformedByUserId,
                    PerformedByName = byName,
                    TargetUserId = targetUserId,
                    TargetUserName = targetUserName,
                    TargetAccountNumber = targetAcctNo
                });
            }

            // 5) Optional 'who' filter after shaping
            if (!string.IsNullOrWhiteSpace(who))
            {
                var needle = who.Trim();
                shaped = shaped.Where(x =>
                       (x.TargetUserName?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (x.TargetAccountNumber?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (x.TargetUserId?.ToString() == needle)
                    || (x.PerformedByName?.Contains(needle, StringComparison.OrdinalIgnoreCase) ?? false)
                    || (x.PerformedByUserId?.ToString() == needle)
                ).ToList();
            }

            return Ok(shaped);
        }
    }
}
