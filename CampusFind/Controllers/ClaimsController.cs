using CampusFind.Data;
using CampusFind.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace CampusFind.Controllers
{
    [Authorize(Roles = "Student,Admin")]
    public class ClaimsController : Controller
    {
        private readonly ApplicationDbContext _context;

        public ClaimsController(ApplicationDbContext context)
        {
            _context = context;
        }

        private string? UserId =>
            User.FindFirstValue(ClaimTypes.NameIdentifier);

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            return View(await _context.ItemClaims
                .AsNoTracking()
                .Include(c => c.Item)
                .Where(c => c.ClaimantId == UserId)
                .OrderByDescending(c => c.CreatedAt)
                .ToListAsync());
        }

        [HttpGet]
        public async Task<IActionResult> Create(int itemId)
        {
            var item = await _context.Items.FindAsync(itemId);

            if (item == null) return NotFound();

            if (!CanClaim(item)) return BadRequest(
                "This item cannot be claimed.");

            if (await ClaimExists(itemId))
                return RedirectToAction(nameof(Index));

            ViewBag.Item = item;
            return View(new ItemClaim { ItemId = itemId });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            int itemId, string evidence)
        {
            var item = await _context.Items.FindAsync(itemId);

            if (item == null) return NotFound();
            if (UserId == null) return Forbid();
            if (!CanClaim(item)) return BadRequest();

            evidence = evidence?.Trim() ?? "";

            if (evidence.Length < 20 || evidence.Length > 1000)
                ModelState.AddModelError("Evidence",
                    "Provide evidence between 20 and 1000 characters.");

            if (await ClaimExists(itemId))
                ModelState.AddModelError("", "You already claimed this item.");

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
            catch (DbUpdateException)
            {
                ModelState.AddModelError("", "Unable to submit claim.");
                ViewBag.Item = item;
                return View(claim);
            }

            TempData["SuccessMessage"] = "Claim submitted successfully!";
            return RedirectToAction(nameof(Index));
        }

        [HttpGet, Authorize(Roles = "Admin")]
        public async Task<IActionResult> Manage()
        {
            return View(await _context.ItemClaims
                .AsNoTracking()
                .Include(c => c.Item)
                .Include(c => c.Claimant)
                .OrderByDescending(c => c.CreatedAt)
                .ToListAsync());
        }

        [HttpPost, Authorize(Roles = "Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Review(
            int id, string status, string? remarks)
        {
            if (status != "Approved" && status != "Rejected")
                return BadRequest();

            if (remarks?.Length > 500) return BadRequest();

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    System.Data.IsolationLevel.Serializable);

            var claim = await _context.ItemClaims
                .Include(c => c.Item)
                .FirstOrDefaultAsync(c => c.Id == id);

            if (claim == null) return NotFound();

            if (claim.Status != "Pending")
                return BadRequest("Claim already reviewed.");

            if (status == "Approved")
            {
                if (claim.Item == null ||
                    claim.Item.ItemType != "Found" ||
                    claim.Item.Status != "Verified")
                    return BadRequest("Item unavailable for approval.");

                if (await _context.ItemClaims.AnyAsync(c =>
                    c.ItemId == claim.ItemId && c.Status == "Approved"))
                    return BadRequest("Another claim is already approved.");

                claim.Item.Status = "Claimed";

                var others = await _context.ItemClaims
                    .Where(c => c.ItemId == claim.ItemId &&
                        c.Id != id && c.Status == "Pending")
                    .ToListAsync();

                foreach (var other in others)
                {
                    other.Status = "Rejected";
                    other.AdminRemarks = "Another claim was approved.";
                    other.ReviewedAt = DateTime.UtcNow;
                }
            }

            claim.Status = status;
            claim.AdminRemarks = remarks;
            claim.ReviewedAt = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["SuccessMessage"] = "Claim reviewed successfully!";
            return RedirectToAction(nameof(Manage));
        }

        private bool CanClaim(Item item) =>
            UserId != null &&
            item.ItemType == "Found" &&
            item.Status == "Verified" &&
            item.OwnerId != UserId;

        private Task<bool> ClaimExists(int itemId) =>
            _context.ItemClaims.AnyAsync(c =>
                c.ItemId == itemId && c.ClaimantId == UserId);
    }
}