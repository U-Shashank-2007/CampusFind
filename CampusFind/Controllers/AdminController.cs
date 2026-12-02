using CampusFind.Data;
using CampusFind.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CampusFind.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _context;

        public AdminController(ApplicationDbContext context)
        {
            _context = context;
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
                    .OrderByDescending(i => i.CreatedAt)
                    .Take(10)
                    .ToListAsync()
            };

            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> Reports()
        {
            return View(await _context.Items
                .AsNoTracking()
                .Include(i => i.Owner)
                .OrderByDescending(i => i.CreatedAt)
                .ToListAsync());
        }

        [HttpGet]
        public async Task<IActionResult> Users()
        {
            return View(await _context.Users
                .AsNoTracking()
                .OrderByDescending(u => u.CreatedAt)
                .ToListAsync());
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateStatus(int id, string status)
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
            if (item.Status == "Claimed" && status != "Resolved")
                return BadRequest("A claimed item can only be marked as recovered.");
            if (status != "Verified" && await _context.ItemClaims.AnyAsync(c =>
                c.ItemId == id && c.Status == "Pending"))
                return BadRequest("Review pending claims before changing this status.");

            item.Status = status;
            await _context.SaveChangesAsync();

            TempData["SuccessMessage"] = "Report status updated.";
            return RedirectToAction(nameof(Reports));
        }
    }
}