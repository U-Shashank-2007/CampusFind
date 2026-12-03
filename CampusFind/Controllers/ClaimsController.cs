using CampusFind.Data;
using CampusFind.Models;
using CampusFind.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Security.Claims;

namespace CampusFind.Controllers
{
    [Authorize(Roles = "Student,Admin")]
    public class ClaimsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly ILogger<ClaimsController> _logger;

        public ClaimsController(ApplicationDbContext context, ILogger<ClaimsController> logger)
        {
            _context = context;
            _logger = logger;
        }

        private string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);

        [HttpGet]
        public async Task<IActionResult> Index(bool showHistory = false)
        {
            if (UserId == null) return Challenge();

            var query = _context.ItemClaims.AsNoTracking()
                .Include(c => c.Item)
                .Where(c => c.ClaimantId == UserId);
            ViewBag.CollectedCount = await _context.ItemClaims.CountAsync(c =>
                c.ClaimantId == UserId && c.Status == "Collected");
            ViewBag.ShowHistory = showHistory;
            ViewBag.ActiveLostReports = await _context.Items.AsNoTracking()
                .Where(i => i.OwnerId == UserId && i.ItemType == "Lost" &&
                    (i.Status == "Verified" || i.Status == "Pending"))
                .OrderByDescending(i => i.IncidentDate)
                .ToListAsync();
            if (!showHistory)
                query = query.Where(c => c.Status != "Collected");
            var claims = await query.OrderByDescending(c => c.CreatedAt).ToListAsync();

            return View(claims);
        }

        // Student confirms physical collection only after administrator approval.
        // Keep the record for audit, but remove it from active student/admin lists.
        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfirmCollection(int id, bool received, int? lostReportId)
        {
            if (UserId == null) return Challenge();
            if (!received)
            {
                TempData["ClaimError"] = "Confirm that the physical item was received.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                await using var transaction = await _context.Database
                    .BeginTransactionAsync(IsolationLevel.Serializable);

                var claim = await _context.ItemClaims
                    .Include(c => c.Item)
                    .FirstOrDefaultAsync(c => c.Id == id && c.ClaimantId == UserId);

                if (claim == null) return NotFound();
                if (claim.Status != "Approved" || claim.Item == null ||
                    claim.Item.Status != "Claimed")
                {
                    TempData["ClaimError"] =
                        "Only approved, uncollected items can be confirmed as collected.";
                    return RedirectToAction(nameof(Index));
                }

                // Optional explicit selection closes the claimant's matching Lost
                // report alongside the approved Found report. No guesswork based
                // on item category alone.
                if (lostReportId.HasValue)
                {
                    var lost = await _context.Items
                        .FirstOrDefaultAsync(i => i.Id == lostReportId.Value &&
                            i.OwnerId == UserId && i.ItemType == "Lost" &&
                            (i.Status == "Verified" || i.Status == "Pending"));

                    if (lost == null || !string.Equals(lost.Category,
                        claim.Item.Category, StringComparison.OrdinalIgnoreCase) ||
                        ItemMatcher.Compare(lost, claim.Item) == null)
                    {
                        TempData["ClaimError"] =
                            "The selected Lost report does not match this approved found item.";
                        return RedirectToAction(nameof(Index));
                    }

                    lost.Status = "Resolved";
                    _logger.LogInformation(
                        "Linked Lost #{LostId} and Found #{FoundId} recovered by {UserId}",
                        lost.Id, claim.Item.Id, UserId);
                }

                claim.Status = "Collected";
                claim.Item.Status = "Resolved";
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                _logger.LogInformation(
                    "Claim {ClaimId} confirmed collected by claimant {ClaimantId}",
                    id, UserId);
                TempData["SuccessMessage"] =
                    "Collection confirmed. This recovery is archived and available in Claim History.";
            }
            catch (DbUpdateException ex)
            {
                _logger.LogWarning(ex, "Unable to confirm collection for claim {ClaimId}", id);
                TempData["ClaimError"] = "Collection confirmation failed; retry once.";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> Create(int itemId)
        {
            var item = await _context.Items.AsNoTracking()
                .FirstOrDefaultAsync(i => i.Id == itemId);

            if (item == null) return NotFound();

            if (!CanClaim(item))
            {
                TempData["ClaimError"] = "This report is not available for ownership claims.";
                return RedirectToAction("Details", "Items", new { id = itemId });
            }

            if (await ClaimExists(itemId))
            {
                TempData["SuccessMessage"] = "You have already submitted a claim for this item.";
                return RedirectToAction(nameof(Index));
            }

            ViewBag.Item = item;
            return View(new ItemClaim { ItemId = itemId });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(int itemId, string? evidence)
        {
            if (UserId == null) return Challenge();

            var item = await _context.Items.FirstOrDefaultAsync(i => i.Id == itemId);
            if (item == null) return NotFound();

            if (!CanClaim(item))
            {
                ModelState.AddModelError("", "This item is no longer available for claims.");
            }

            evidence = evidence?.Trim() ?? "";
            if (evidence.Length < 20 || evidence.Length > 1000)
            {
                ModelState.AddModelError("Evidence",
                    "Evidence must contain between 20 and 1000 characters.");
            }

            if (await ClaimExists(itemId))
                ModelState.AddModelError("", "You have already claimed this item.");

            var claim = new ItemClaim
            {
                ItemId = itemId,
                ClaimantId = UserId,
                Evidence = evidence,
                Status = "Pending"
            };

            if (!ModelState.IsValid)
            {
                ViewBag.Item = item;
                return View(claim);
            }

            try
            {
                _context.ItemClaims.Add(claim);
                await _context.SaveChangesAsync();
            }
            catch (DbUpdateException exception)
            {
                _logger.LogWarning(exception, "Unable to create ownership claim for item {ItemId}", itemId);
                ModelState.AddModelError("",
                    "Unable to submit your claim. The item may already have a claim or is no longer available.");
                ViewBag.Item = item;
                return View(claim);
            }

            TempData["SuccessMessage"] = item.Status == "Pending"
                ? "Claim submitted! An administrator will first verify the found report, then review your ownership evidence."
                : "Claim submitted! An administrator will review your ownership evidence.";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet, Authorize(Roles = "Admin")]
        public async Task<IActionResult> Manage(string? status, string? search, int page = 1)
        {
            const int pageSize = 12;
            if (page < 1) page = 1;

            string[] validStatuses = { "Pending", "Approved", "Rejected", "Collected" };
            if (!string.IsNullOrWhiteSpace(status) && !validStatuses.Contains(status))
                status = null;

            search = search?.Trim();
            if (search?.Length > 100) search = search[..100];

            var all = _context.ItemClaims.AsNoTracking();
            ViewBag.TotalClaims = await all.CountAsync();
            ViewBag.PendingClaims = await all.CountAsync(c => c.Status == "Pending");
            ViewBag.ApprovedClaims = await all.CountAsync(c => c.Status == "Approved");
            ViewBag.RejectedClaims = await all.CountAsync(c => c.Status == "Rejected");
            ViewBag.CollectedClaims = await all.CountAsync(c => c.Status == "Collected");

            var query = all.AsQueryable();
            // Active queue is the default. Historical collections remain accessible
            // using the Collected status filter for audit.
            if (status == null) query = query.Where(c => c.Status != "Collected");
            else query = query.Where(c => c.Status == status);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.ToLower();
                query = query.Where(c =>
                    (c.Item != null && c.Item.ItemName.ToLower().Contains(term)) ||
                    (c.Claimant != null &&
                        (c.Claimant.FullName.ToLower().Contains(term) ||
                         c.Claimant.RegistrationNumber.ToLower().Contains(term) ||
                         (c.Claimant.Email != null && c.Claimant.Email.ToLower().Contains(term)))));
            }

            int total = await query.CountAsync();
            int pages = Math.Max(1, (int)Math.Ceiling(total / (double)pageSize));
            page = Math.Min(page, pages);

            var claims = await query
                .Include(c => c.Item)
                .Include(c => c.Claimant)
                .OrderBy(c => c.Status == "Pending" ? 0 : 1)
                .ThenByDescending(c => c.CreatedAt)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            ViewBag.FilterStatus = status ?? "";
            ViewBag.SearchQuery = search ?? "";
            ViewBag.CurrentPage = page;
            ViewBag.TotalPages = pages;
            ViewBag.FilteredCount = total;

            return View(claims);
        }

        [HttpPost, Authorize(Roles = "Admin"), ValidateAntiForgeryToken]
        public async Task<IActionResult> Review(int id, string status, string? remarks)
        {
            if (status != "Approved" && status != "Rejected")
                return BadRequest("Invalid claim decision.");

            remarks = remarks?.Trim();
            if (remarks?.Length > 500)
                return BadRequest("Remarks must be 500 characters or fewer.");

            if (status == "Rejected" && string.IsNullOrWhiteSpace(remarks))
            {
                TempData["ClaimError"] = "Please provide a reason before rejecting a claim.";
                return RedirectToAction(nameof(Manage));
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable);

            try
            {
                var claim = await _context.ItemClaims
                    .Include(c => c.Item)
                    .FirstOrDefaultAsync(c => c.Id == id);

                if (claim == null) return NotFound();

                if (claim.Status != "Pending")
                {
                    TempData["ClaimError"] = "This claim has already been reviewed.";
                    return RedirectToAction(nameof(Manage));
                }

                if (status == "Approved")
                {
                    if (claim.Item == null ||
                        claim.Item.ItemType != "Found" ||
                        claim.Item.Status != "Verified")
                    {
                        TempData["ClaimError"] = "The item is not available for approval.";
                        return RedirectToAction(nameof(Manage));
                    }

                    if (await _context.ItemClaims.AnyAsync(c =>
                        c.ItemId == claim.ItemId && c.Status == "Approved"))
                    {
                        TempData["ClaimError"] = "Another claim is already approved for this item.";
                        return RedirectToAction(nameof(Manage));
                    }

                    claim.Item.Status = "Claimed";

                    var competitors = await _context.ItemClaims
                        .Where(c => c.ItemId == claim.ItemId &&
                            c.Id != id && c.Status == "Pending")
                        .ToListAsync();

                    foreach (var other in competitors)
                    {
                        other.Status = "Rejected";
                        other.AdminRemarks = "Another ownership claim was approved.";
                        other.ReviewedAt = DateTime.UtcNow;
                    }
                }

                claim.Status = status;
                claim.AdminRemarks = remarks;
                claim.ReviewedAt = DateTime.UtcNow;
                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["SuccessMessage"] =
                    status == "Approved" ? "Claim approved. The item is now marked Claimed."
                                         : "Claim rejected. The claimant can view your remarks.";
            }
            catch (DbUpdateException exception)
            {
                _logger.LogWarning(exception, "Claim review conflict for claim {ClaimId}", id);
                TempData["ClaimError"] = "The claim could not be updated. Refresh and try again.";
            }

            return RedirectToAction(nameof(Manage));
        }

        private bool CanClaim(Item item) =>
            UserId != null &&
            item.ItemType == "Found" &&
            (item.Status == "Pending" || item.Status == "Verified") &&
            item.OwnerId != UserId;

        private Task<bool> ClaimExists(int itemId) =>
            _context.ItemClaims.AnyAsync(c =>
                c.ItemId == itemId && c.ClaimantId == UserId);
    }
}
