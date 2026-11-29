using CampusFind.Data;
using CampusFind.Models;
using CampusFind.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CampusFind.Controllers
{
    public class AccountController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<AccountController> _logger;

        public AccountController(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            ApplicationDbContext context,
            ILogger<AccountController> logger)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _context = context;
            _logger = logger;
        }

        [HttpGet, AllowAnonymous]
        public IActionResult Register()
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            return View(new RegisterViewModel());
        }

        [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            if (!ModelState.IsValid) return View(model);

            var email = model.Email.Trim();
            var regNo = model.RegistrationNumber.Trim().ToUpperInvariant();

            if (await _userManager.FindByEmailAsync(email) != null)
            {
                ModelState.AddModelError("Email", "Email already registered.");
                return View(model);
            }

            if (await _context.Users.AnyAsync(u => u.RegistrationNumber == regNo))
            {
                ModelState.AddModelError("RegistrationNumber",
                    "Registration number already exists.");
                return View(model);
            }

            var user = new ApplicationUser
            {
                FullName = model.FullName.Trim(),
                RegistrationNumber = regNo,
                Department = model.Department.Trim(),
                Email = email,
                UserName = email,
                CreatedAt = DateTime.UtcNow
            };

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                var result = await _userManager.CreateAsync(user, model.Password);

                if (!result.Succeeded)
                {
                    await transaction.RollbackAsync();
                    foreach (var error in result.Errors)
                        ModelState.AddModelError("", error.Description);

                    return View(model);
                }

                var role = await _userManager.AddToRoleAsync(user, "Student");

                if (!role.Succeeded)
                {
                    await transaction.RollbackAsync();
                    ModelState.AddModelError("", "Unable to assign student role.");
                    return View(model);
                }

                await transaction.CommitAsync();
            }
            catch (DbUpdateException ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Registration failed.");
                ModelState.AddModelError("", "Registration failed. Try again.");
                return View(model);
            }

            await _signInManager.SignInAsync(user, false);
            TempData["SuccessMessage"] = "Account created successfully!";
            return RedirectToAction("Index", "Home");
        }

        [HttpGet, AllowAnonymous]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;
            return View(new LoginViewModel());
        }

        [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(
            LoginViewModel model, string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = Url.IsLocalUrl(returnUrl) ? returnUrl : null;

            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            if (!ModelState.IsValid) return View(model);

            var result = await _signInManager.PasswordSignInAsync(
                model.Email.Trim(), model.Password, model.RememberMe, true);

            if (result.Succeeded)
            {
                TempData["SuccessMessage"] = "Welcome back to CampusFind!";

                if (Url.IsLocalUrl(returnUrl))
                    return LocalRedirect(returnUrl!);

                return RedirectToAction("Index", "Home");
            }

            ModelState.AddModelError("", result.IsLockedOut
                ? "Account temporarily locked. Try again later."
                : result.IsNotAllowed
                    ? "Unable to sign in. Contact support."
                    : "Invalid email or password.");

            return View(model);
        }

        [HttpPost, Authorize, ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await _signInManager.SignOutAsync();
            TempData["SuccessMessage"] = "Logged out successfully.";
            return RedirectToAction("Index", "Home");
        }

        [HttpGet, AllowAnonymous]
        public IActionResult AccessDenied()
        {
            Response.StatusCode = 403;
            return View();
        }

        [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
        public async Task<IActionResult> SwitchAccount()
        {
            await _signInManager.SignOutAsync();
            return RedirectToAction(nameof(Login));
        }

        [HttpGet, Authorize(Roles = "Student,Admin")]
        public async Task<IActionResult> Profile()
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Challenge();

            return View(new ProfileViewModel
            {
                FullName = user.FullName,
                Department = user.Department,
                Email = user.Email ?? "",
                RegistrationNumber = user.RegistrationNumber,
                CreatedAt = user.CreatedAt
            });
        }

        [HttpPost, Authorize(Roles = "Student,Admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Profile(
            [Bind("FullName,Department")] ProfileViewModel model)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null) return Challenge();

            model.Email = user.Email ?? "";
            model.RegistrationNumber = user.RegistrationNumber;
            model.CreatedAt = user.CreatedAt;

            ModelState.Remove(nameof(model.Email));
            ModelState.Remove(nameof(model.RegistrationNumber));
            ModelState.Remove(nameof(model.CreatedAt));

            if (!ModelState.IsValid) return View(model);

            user.FullName = model.FullName.Trim();
            user.Department = model.Department.Trim();

            var result = await _userManager.UpdateAsync(user);

            if (!result.Succeeded)
            {
                foreach (var error in result.Errors)
                    ModelState.AddModelError("", error.Description);

                return View(model);
            }

            await _signInManager.RefreshSignInAsync(user);
            TempData["SuccessMessage"] = "Profile updated successfully!";

            return RedirectToAction(nameof(Profile));
        }
    }
}