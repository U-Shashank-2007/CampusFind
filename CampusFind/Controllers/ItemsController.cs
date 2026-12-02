using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using CampusFind.Data;
using CampusFind.Models;

namespace CampusFind.Controllers
{
    public class ItemsController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IWebHostEnvironment _environment;
        private readonly ILogger<ItemsController> _logger;

        private const long MaxFileSize = 5 * 1024 * 1024;

        private static readonly string[] AllowedExtensions =
        {
            ".jpg", ".jpeg", ".png", ".webp"
        };

        public ItemsController(
            ApplicationDbContext context,
            IWebHostEnvironment environment,
            ILogger<ItemsController> logger)
        {
            _context = context;
            _environment = environment;
            _logger = logger;
        }

        // ==========================================
        // SEARCH, FILTER AND SORT ITEMS
        // ==========================================

        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> Index(
            string? search,
            string? category,
            string? itemType,
            string? status,
            string? sort)
        {
            var items = _context.Items
                .AsNoTracking()
                .Where(i => i.Status != "Resolved")
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(search))
            {
                search = search.Trim();

                items = items.Where(i =>
                    i.ItemName.Contains(search) ||
                    i.Description.Contains(search) ||
                    i.Location.Contains(search));
            }

            if (!string.IsNullOrWhiteSpace(category))
            {
                items = items.Where(i =>
                    i.Category == category);
            }

            if (!string.IsNullOrWhiteSpace(itemType))
            {
                items = items.Where(i =>
                    i.ItemType == itemType);
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                items = items.Where(i =>
                    i.Status == status);
            }

            if (sort == "oldest")
            {
                items = items.OrderBy(i => i.IncidentDate);
            }
            else
            {
                items = items.OrderByDescending(i => i.IncidentDate);
            }

            ViewBag.Search = search;
            ViewBag.Category = category;
            ViewBag.ItemType = itemType;
            ViewBag.Status = status;
            ViewBag.Sort = sort;

            ViewBag.Categories = await _context.Items
                .Select(i => i.Category)
                .Distinct()
                .OrderBy(c => c)
                .ToListAsync();

            ViewBag.Statuses = await _context.Items
                .Where(i => i.Status != "Resolved")
                .Select(i => i.Status)
                .Distinct()
                .OrderBy(s => s)
                .ToListAsync();

            var result = await items.ToListAsync();

            ViewBag.ResultCount = result.Count;

            return View(result);
        }

        // Reports belonging to the currently signed-in user.
        [HttpGet]
        [Authorize(Roles = "Student,Admin")]
        public async Task<IActionResult> MyReports(bool includeResolved = false)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(userId)) return Challenge();

            var query = _context.Items.AsNoTracking()
                .Where(i => i.OwnerId == userId);
            if (!includeResolved)
                query = query.Where(i => i.Status != "Resolved");

            ViewBag.IncludeResolved = includeResolved;
            ViewBag.ResolvedCount = await _context.Items.CountAsync(i =>
                i.OwnerId == userId && i.Status == "Resolved");

            var reports = await query.OrderByDescending(i => i.CreatedAt).ToListAsync();
            return View(reports);
        }

        // ==========================================
        // DISPLAY ITEM DETAILS
        // ==========================================

        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> Details(int id)
        {
            var item = await _context.Items
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.Id == id);

            if (item == null)
            {
                return NotFound();
            }

            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (userId != null && item.ItemType == "Found")
            {
                ViewBag.MyClaimStatus = await _context.ItemClaims.AsNoTracking()
                    .Where(c => c.ItemId == id && c.ClaimantId == userId)
                    .Select(c => c.Status)
                    .FirstOrDefaultAsync();
            }

            return View(item);
        }

        // ==========================================
        // DISPLAY CREATE FORM
        // ==========================================

        [HttpGet]
        [Authorize(Roles = "Student,Admin")]
        public IActionResult Create()
        {
            return View();
        }

        // ==========================================
        // CREATE ITEM WITH OPTIONAL IMAGE
        // ==========================================

        [HttpPost]
        [Authorize(Roles = "Student,Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            [Bind("ItemName,Description,Category,ItemType,Location,IncidentDate")]
            Item item,
            IFormFile? imageFile)
        {
            if (!ModelState.IsValid)
            {
                return View(item);
            }

            // Assign ownership to authenticated user

            var ownerId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            if (string.IsNullOrEmpty(ownerId))
            {
                return Forbid();
            }

            item.OwnerId = ownerId;

            string? uploadedImage = null;

            try
            {
                if (imageFile != null)
                {
                    uploadedImage = await SaveImageAsync(imageFile);

                    if (uploadedImage == null)
                    {
                        return View(item);
                    }
                }

                item.ImagePath = uploadedImage;
                item.Status = "Pending";
                item.CreatedAt = DateTime.Now;

                _context.Items.Add(item);

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] =
                    "Item reported successfully!";

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                DeleteImage(uploadedImage);

                item.ImagePath = null;

                _logger.LogError(ex, "Failed to create item.");

                ModelState.AddModelError("",
                    "Unable to save the item. Please try again.");

                return View(item);
            }
        }

        // ==========================================
        // DISPLAY EDIT FORM
        // ==========================================

        [HttpGet]
        [Authorize(Roles = "Student,Admin")]
        public async Task<IActionResult> Edit(int id)
        {
            var item = await _context.Items.FindAsync(id);

            if (item == null)
            {
                return NotFound();
            }

            // Verify ownership or administrator privileges

            if (!CanManage(item))
            {
                return Forbid();
            }

            if (item.Status == "Claimed" || item.Status == "Resolved")
                return BadRequest("Recovered or claimed reports cannot be edited.");

            return View(item);
        }

        // ==========================================
        // UPDATE ITEM AND REPLACE IMAGE
        // ==========================================

        [HttpPost]
        [Authorize(Roles = "Student,Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id,
            [Bind("Id,ItemName,Description,Category,ItemType,Location,IncidentDate")]
            Item item,
            IFormFile? imageFile)
        {
            if (id != item.Id)
            {
                return NotFound();
            }

            var existingItem = await _context.Items.FindAsync(id);

            if (existingItem == null)
            {
                return NotFound();
            }

            // Prevent unauthorized modifications

            if (!CanManage(existingItem))
            {
                return Forbid();
            }

            if (existingItem.Status == "Claimed" || existingItem.Status == "Resolved")
                return BadRequest("Recovered or claimed reports cannot be edited.");

            item.ImagePath = existingItem.ImagePath;
            item.Status = existingItem.Status;
            item.CreatedAt = existingItem.CreatedAt;
            item.OwnerId = existingItem.OwnerId;

            if (!ModelState.IsValid)
            {
                return View(item);
            }

            if (await _context.ItemClaims.AnyAsync(c => c.ItemId == id) &&
                existingItem.ItemType != item.ItemType)
            {
                ModelState.AddModelError("ItemType", "Report type cannot change after claims were submitted.");
                return View(item);
            }

            string? oldImage = existingItem.ImagePath;
            string? newImage = null;

            try
            {
                if (imageFile != null)
                {
                    newImage = await SaveImageAsync(imageFile);

                    if (newImage == null)
                    {
                        return View(item);
                    }
                }

                existingItem.ItemName = item.ItemName;
                existingItem.Description = item.Description;
                existingItem.Category = item.Category;
                existingItem.ItemType = item.ItemType;
                existingItem.Location = item.Location;
                existingItem.IncidentDate = item.IncidentDate;

                if (newImage != null)
                {
                    existingItem.ImagePath = newImage;
                }

                await _context.SaveChangesAsync();

                // Delete previous image after successful update

                if (newImage != null)
                {
                    DeleteImage(oldImage);
                }

                TempData["SuccessMessage"] =
                    "Item updated successfully!";

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                DeleteImage(newImage);

                _logger.LogError(ex,
                    "Failed to update item {ItemId}.", id);

                ModelState.AddModelError("",
                    "Unable to update the item. Please try again.");

                return View(item);
            }
        }

        // ==========================================
        // DISPLAY DELETE CONFIRMATION
        // ==========================================

        [HttpGet]
        [Authorize(Roles = "Student,Admin")]
        public async Task<IActionResult> Delete(int id)
        {
            var item = await _context.Items.FindAsync(id);

            if (item == null)
            {
                return NotFound();
            }

            if (!CanManage(item)) return Forbid();
            if (item.Status == "Claimed" || item.Status == "Resolved")
                return BadRequest("Recovered items are archived and cannot be deleted.");

            return View(item);
        }

        // ==========================================
        // DELETE ITEM AND ASSOCIATED IMAGE
        // ==========================================

        [HttpPost, ActionName("Delete")]
        [Authorize(Roles = "Student,Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var item = await _context.Items.FindAsync(id);

            if (item == null)
            {
                return NotFound();
            }

            // Prevent unauthorized deletion

            if (!CanManage(item))
            {
                return Forbid();
            }

            if (item.Status == "Claimed" || item.Status == "Resolved")
                return BadRequest("Recovered items cannot be deleted.");

            if (await _context.ItemClaims.AnyAsync(c => c.ItemId == id))
            {
                ModelState.AddModelError("", "Reports with claim history cannot be deleted.");
                return View("Delete", item);
            }

            string? imagePath = item.ImagePath;

            try
            {
                _context.Items.Remove(item);

                await _context.SaveChangesAsync();

                // Remove image after successful database deletion

                DeleteImage(imagePath);

                TempData["SuccessMessage"] =
                    "Item deleted successfully!";

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Failed to delete item {ItemId}.", id);

                ModelState.AddModelError("",
                    "Unable to delete the item.");

                return View("Delete", item);
            }
        }

        // ==========================================
        // ITEM OWNERSHIP VERIFICATION
        // ==========================================

        private bool CanManage(Item item)
        {
            // Administrators can manage all reports

            if (User.IsInRole("Admin"))
            {
                return true;
            }

            // Students can manage only their own reports

            var userId = User.FindFirstValue(
                ClaimTypes.NameIdentifier);

            return !string.IsNullOrEmpty(userId) &&
                   item.OwnerId == userId;
        }

        // ==========================================
        // VALIDATE AND SAVE IMAGE
        // ==========================================

        private async Task<string?> SaveImageAsync(IFormFile file)
        {
            if (file.Length == 0)
            {
                ModelState.AddModelError("imageFile",
                    "The selected file is empty.");

                return null;
            }

            if (file.Length > MaxFileSize)
            {
                ModelState.AddModelError("imageFile",
                    "Image size must not exceed 5 MB.");

                return null;
            }

            string extension = Path.GetExtension(file.FileName)
                .ToLowerInvariant();

            if (!AllowedExtensions.Contains(extension))
            {
                ModelState.AddModelError("imageFile",
                    "Only JPG, JPEG, PNG and WEBP images are allowed.");

                return null;
            }

            if (!await IsValidImageSignatureAsync(file, extension))
            {
                ModelState.AddModelError("imageFile",
                    "The selected file does not have a valid image signature.");

                return null;
            }

            string uploadFolder = Path.Combine(
                _environment.WebRootPath,
                "uploads",
                "items");

            Directory.CreateDirectory(uploadFolder);

            string uniqueFileName =
                Guid.NewGuid().ToString("N") + extension;

            string filePath = Path.Combine(
                uploadFolder,
                uniqueFileName);

            string relativePath =
                "/uploads/items/" + uniqueFileName;

            try
            {
                await using (var stream = new FileStream(
                    filePath,
                    FileMode.CreateNew))
                {
                    await file.CopyToAsync(stream);
                }

                return relativePath;
            }
            catch
            {
                DeleteImage(relativePath);
                throw;
            }
        }

        // ==========================================
        // VALIDATE IMAGE FILE SIGNATURE
        // ==========================================

        private async Task<bool> IsValidImageSignatureAsync(
            IFormFile file,
            string extension)
        {
            byte[] header = new byte[12];

            using var stream = file.OpenReadStream();

            int bytesRead = 0;

            while (bytesRead < header.Length)
            {
                int count = await stream.ReadAsync(
                    header.AsMemory(
                        bytesRead,
                        header.Length - bytesRead));

                if (count == 0)
                {
                    break;
                }

                bytesRead += count;
            }

            // JPG / JPEG

            if (extension == ".jpg" || extension == ".jpeg")
            {
                return bytesRead >= 3 &&
                       header[0] == 0xFF &&
                       header[1] == 0xD8 &&
                       header[2] == 0xFF;
            }

            // PNG

            if (extension == ".png")
            {
                return bytesRead >= 8 &&
                       header[0] == 0x89 &&
                       header[1] == 0x50 &&
                       header[2] == 0x4E &&
                       header[3] == 0x47 &&
                       header[4] == 0x0D &&
                       header[5] == 0x0A &&
                       header[6] == 0x1A &&
                       header[7] == 0x0A;
            }

            // WEBP

            if (extension == ".webp")
            {
                return bytesRead >= 12 &&
                       header[0] == 0x52 &&
                       header[1] == 0x49 &&
                       header[2] == 0x46 &&
                       header[3] == 0x46 &&
                       header[8] == 0x57 &&
                       header[9] == 0x45 &&
                       header[10] == 0x42 &&
                       header[11] == 0x50;
            }

            return false;
        }

        // ==========================================
        // SAFELY DELETE STORED IMAGE
        // ==========================================

        private void DeleteImage(string? imagePath)
        {
            if (string.IsNullOrWhiteSpace(imagePath))
            {
                return;
            }

            const string prefix = "/uploads/items/";

            if (!imagePath.StartsWith(
                prefix, StringComparison.Ordinal))
            {
                return;
            }

            string fileName = Path.GetFileName(imagePath);

            if (imagePath != prefix + fileName ||
                !Guid.TryParseExact(
                    Path.GetFileNameWithoutExtension(fileName),
                    "N", out _) ||
                !AllowedExtensions.Contains(
                    Path.GetExtension(fileName).ToLowerInvariant()))
            {
                return;
            }

            string fullPath = Path.Combine(
                _environment.WebRootPath,
                "uploads",
                "items",
                fileName);

            try
            {
                if (System.IO.File.Exists(fullPath))
                {
                    System.IO.File.Delete(fullPath);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex,
                    "Unable to delete image {ImagePath}.",
                    imagePath);
            }
        }
    }
}