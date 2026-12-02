using CampusFind.Data;
using CampusFind.Services;
using CampusFind.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace CampusFind.Controllers;
[Authorize(Roles = "Student,Admin")]
public class MatchesController : Controller
{
    private readonly ApplicationDbContext _context;
    public MatchesController(ApplicationDbContext context) => _context = context;

    [HttpGet]
    public async Task<IActionResult> Index(int id)
    {
        var report = await _context.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id);
        if (report == null) return NotFound();
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!User.IsInRole("Admin") && (userId == null || report.OwnerId != userId))
            return Forbid();
        if (report.ItemType != "Lost" && report.ItemType != "Found")
            return BadRequest("Only lost and found reports can be matched.");

        bool adminView = User.IsInRole("Admin");
        string counterpart = report.ItemType == "Lost" ? "Found" : "Lost";
        DateTime firstDate = report.IncidentDate.Date.AddDays(-60);
        DateTime lastDate = report.IncidentDate.Date.AddDays(60);
        var candidates = await _context.Items.AsNoTracking()
            .Where(i => i.Id != id && i.ItemType == counterpart &&
                        i.Category == report.Category &&
                        (i.Status == "Verified" || (adminView && i.Status == "Pending")) &&
                        i.IncidentDate >= firstDate && i.IncidentDate <= lastDate)
            .OrderByDescending(i => i.IncidentDate)
            .Take(300)
            .ToListAsync();
        var matches = candidates.Select(i => ItemMatcher.Compare(report, i))
            .Where(m => m != null)
            .Cast<ItemMatchResult>()
            .OrderByDescending(m => m.Score)
            .ThenByDescending(m => m.Item.IncidentDate)
            .Take(12)
            .ToList();
        return View(new ItemMatchViewModel { SourceItem = report, Matches = matches });
    }
}
