using CampusFind.Data;
using CampusFind.ViewModels;
using CampusFind.Models;
using CampusFind.Services;
using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CampusFind.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<AdminController> _logger;

        public AdminController(ApplicationDbContext context, ILogger<AdminController> logger)
        {
            _context = context;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            ViewBag.PendingClaims = await _context.ItemClaims
                .CountAsync(c => c.Status == "Pending");

            var model = new AdminDashboardViewModel
            {
                TotalUsers = await _context.Users.CountAsync(),
                TotalItems = await _context.Items.CountAsync(),
                LostItems = await _context.Items.CountAsync(i => i.ItemType == "Lost"),
                FoundItems = await _context.Items.CountAsync(i => i.ItemType == "Found"),
                PendingItems = await _context.Items.CountAsync(i => i.Status == "Pending"),
                ResolvedItems = await _context.Items.CountAsync(i => i.Status == "Resolved"),

                RecentItems = await _context.Items
                    .AsNoTracking()
                    .Include(i => i.Owner)
                    .Where(i => i.Status != "Resolved")
                    .OrderByDescending(i => i.CreatedAt)
                    .Take(10)
                    .ToListAsync()
            };

            return View(model);
        }

        // Paginated report administration avoids loading every report into one view.
        [HttpGet]
        public async Task<IActionResult> Reports(
            string? search, string? status, bool showHistory = false, int page = 1)
        {
            const int pageSize = 15;
            page = Math.Max(1, page);
            search = search?.Trim();
            if (search?.Length > 100) search = search[..100];

            var allowed = new[] { "Pending", "Verified", "Claimed", "Resolved", "Rejected" };
            if (!string.IsNullOrWhiteSpace(status) && !allowed.Contains(status))
                status = null;

            var query = _context.Items.AsNoTracking().AsQueryable();
            if (!showHistory && status != "Resolved")
                query = query.Where(i => i.Status != "Resolved");
            if (status != null)
                query = query.Where(i => i.Status == status);
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(i => i.ItemName.Contains(search) ||
                    i.Location.Contains(search) || i.Category.Contains(search));

            var total = await query.CountAsync();
            var pages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
            page = Math.Min(page, pages);
            var items = await query
                .Include(i => i.Owner)
                .OrderByDescending(i => i.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            ViewBag.Search = search ?? "";
            ViewBag.Status = status ?? "";
            ViewBag.ShowHistory = showHistory;
            ViewBag.CurrentPage = page;
            ViewBag.TotalPages = pages;
            ViewBag.TotalResults = total;
            ViewBag.ArchivedCount = await _context.Items
                .CountAsync(i => i.Status == "Resolved");
            return View(items);
        }

        [HttpGet]
        public async Task<IActionResult> Users()
        {
            return View(await _context.Users
                .AsNoTracking()
                .OrderByDescending(u => u.CreatedAt)
                .ToListAsync());
        }

        // Administrator matching queue includes unverified reports so that
        // pending Lost and Found reports can be reviewed together.
        [HttpGet]
        public async Task<IActionResult> Matches()
        {
            var reports = await _context.Items.AsNoTracking()
                .Include(i => i.Owner)
                .Where(i => (i.ItemType == "Lost" || i.ItemType == "Found") &&
                    (i.Status == "Pending" || i.Status == "Verified"))
                .OrderByDescending(i => i.CreatedAt)
                .Take(600)
                .ToListAsync();

            var lost = reports.Where(i => i.ItemType == "Lost").ToList();
            var foundByCategory = reports
                .Where(i => i.ItemType == "Found")
                .GroupBy(i => i.Category.Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

            var pairs = new List<AdminMatchPair>();
            foreach (var report in lost)
            {
                if (!foundByCategory.TryGetValue(report.Category.Trim(), out var candidates))
                    continue;

                foreach (var candidate in candidates)
                {
                    if (Math.Abs((report.IncidentDate.Date - candidate.IncidentDate.Date).TotalDays) > 60)
                        continue;

                    var matched = ItemMatcher.Compare(report, candidate);
                    if (matched == null) continue;

                    pairs.Add(new AdminMatchPair
                    {
                        Lost = report,
                        Found = candidate,
                        Score = matched.Score,
                        Explanation = matched.Explanation
                    });
                }
            }

            var model = new AdminMatchReviewViewModel
            {
                Matches = pairs.OrderByDescending(m => m.Score)
                    .ThenByDescending(m => m.Found.IncidentDate)
                    .Take(80).ToList(),
                PendingReports = reports.Count(i => i.Status == "Pending"),
                VerifiedReports = reports.Count(i => i.Status == "Verified")
            };

            return View(model);
        }

        // Privileged approval must be tied to a specific lost report, a specific
        // found report, and independently checked ownership evidence.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> AuthorizeReturn(
            int lostId, int foundId, string? verificationNotes, bool identityConfirmed)
        {
            verificationNotes = verificationNotes?.Trim();
            if (!identityConfirmed || verificationNotes == null ||
                verificationNotes.Length < 20 || verificationNotes.Length > 350)
            {
                TempData["RecoveryError"] =
                    "Verify the claimant's identity and provide 20–350 characters of evidence before authorizing return.";
                return RedirectToAction(nameof(Matches));
            }

            if (lostId == foundId)
                return BadRequest("Choose two different reports.");

            try
            {
                await using var transaction = await _context.Database
                    .BeginTransactionAsync(IsolationLevel.Serializable);

                var lost = await _context.Items.FirstOrDefaultAsync(i => i.Id == lostId);
                var found = await _context.Items.FirstOrDefaultAsync(i => i.Id == foundId);

                if (lost == null || found == null)
                    return NotFound();

                if (lost.ItemType != "Lost" || found.ItemType != "Found" ||
                    lost.Status != "Verified" || found.Status != "Verified" ||
                    string.IsNullOrWhiteSpace(lost.OwnerId) ||
                    string.IsNullOrWhiteSpace(found.OwnerId) ||
                    lost.OwnerId == found.OwnerId ||
                    !string.Equals(lost.Category.Trim(), found.Category.Trim(),
                        StringComparison.OrdinalIgnoreCase) ||
                    ItemMatcher.Compare(lost, found) == null)
                {
                    TempData["RecoveryError"] =
                        "Both reports must be Verified, plausibly matched, and have distinct reporters.";
                    return RedirectToAction(nameof(Matches));
                }

                if (await _context.ItemClaims.AnyAsync(c =>
                    c.ItemId == found.Id && c.Status == "Approved"))
                {
                    TempData["RecoveryError"] = "The found item already has an approved claim.";
                    return RedirectToAction(nameof(Matches));
                }

                var claim = await _context.ItemClaims
                    .FirstOrDefaultAsync(c => c.ItemId == found.Id && c.ClaimantId == lost.OwnerId);

                if (claim != null && claim.Status != "Pending")
                {
                    TempData["RecoveryError"] =
                        "The reporter already has a reviewed claim for this item.";
                    return RedirectToAction(nameof(Matches));
                }

                var adminId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                var adminRemark = $"Authorized return against Lost report #{lost.Id}. " +
                    $"Admin ID: {adminId}. Verified evidence: {verificationNotes}";

                if (adminRemark.Length > 500)
                    return BadRequest("Verification notes are too long.");

                if (claim == null)
                {
                    claim = new ItemClaim
                    {
                        ItemId = found.Id,
                        ClaimantId = lost.OwnerId,
                        Evidence = $"Ownership verified by campus administrator against Lost report #{lost.Id}. {verificationNotes}",
                        Status = "Approved",
                        AdminRemarks = adminRemark,
                        ReviewedAt = DateTime.UtcNow
                    };
                    _context.ItemClaims.Add(claim);
                }
                else
                {
                    claim.Status = "Approved";
                    claim.AdminRemarks = adminRemark;
                    claim.ReviewedAt = DateTime.UtcNow;
                }

                var competitors = await _context.ItemClaims
                    .Where(c => c.ItemId == found.Id &&
                        c.ClaimantId != lost.OwnerId && c.Status == "Pending")
                    .ToListAsync();

                foreach (var other in competitors)
                {
                    other.Status = "Rejected";
                    other.AdminRemarks = "Another ownership claim was approved after identity verification.";
                    other.ReviewedAt = DateTime.UtcNow;
                }

                found.Status = "Claimed";
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                _logger.LogInformation(
                    "Admin {AdminId} authorized claim for Lost #{LostId} and Found #{FoundId}",
                    adminId, lostId, foundId);
                TempData["SuccessMessage"] =
                    "Return authorized and Found item marked Claimed. After physical handover, mark both reports Resolved.";
            }
            catch (DbUpdateException ex)
            {
                _logger.LogWarning(ex,
                    "Recovery authorization failed for Lost #{LostId} and Found #{FoundId}", lostId, foundId);
                TempData["RecoveryError"] =
                    "The item or claim changed during review. Refresh the page and retry.";
            }

            return RedirectToAction(nameof(Matches));
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(int id, string status, string? returnUrl = null)
        {
            string[] allowed = { "Pending", "Verified", "Resolved", "Rejected" };

            if (!allowed.Contains(status))
                return BadRequest("Invalid status.");

            var item = await _context.Items.FindAsync(id);

            if (item == null) return NotFound();

            bool hasApprovedClaim = await _context.ItemClaims.AnyAsync(c =>
                c.ItemId == id && c.Status == "Approved");
            if (hasApprovedClaim && status != "Resolved")
                return BadRequest("An approved claim cannot be reopened or rejected.");
            if (item.Status == "Claimed")
                return BadRequest("Await the student's Confirm Collection action before archiving this found report.");
            if (item.Status == "Resolved")
                return BadRequest("Archived reports cannot be modified.");
            if (status != "Verified" && await _context.ItemClaims.AnyAsync(c =>
                c.ItemId == id && c.Status == "Pending"))
                return BadRequest("Review pending claims before changing this status.");

            item.Status = status;
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = "Report status updated.";
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return LocalRedirect(returnUrl);
            return RedirectToAction(nameof(Reports));
        }
    }
}