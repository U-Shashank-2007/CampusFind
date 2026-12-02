using CampusFind.Data;
using CampusFind.Models;
using CampusFind.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Security.Cryptography;
using System.Text;

namespace CampusFind.Controllers
{
    public class AccountController : Controller
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly ApplicationDbContext _context;
        private readonly ILogger<AccountController> _logger;
        private readonly IConfiguration _configuration;
        private readonly IWebHostEnvironment _environment;

        public AccountController(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            ApplicationDbContext context,
            ILogger<AccountController> logger,
            IConfiguration configuration,
            IWebHostEnvironment environment)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _context = context;
            _logger = logger;
            _configuration = configuration;
            _environment = environment;
        }

        // Administrator registration is enabled only for local development,
        // with a strong private setup code and no existing administrators.
        private async Task<bool> CanRegisterFirstAdminAsync()
        {
            var setupCode = _configuration["LocalAdminSignup:SetupCode"];
            if (!_environment.IsDevelopment() || string.IsNullOrEmpty(setupCode) || setupCode.Length < 24)
                return false;

            var adminRoleId = await _context.Roles
                .Where(r => r.NormalizedName == "ADMIN")
                .Select(r => r.Id)
                .FirstOrDefaultAsync();

            return adminRoleId != null &&
                !await _context.UserRoles.AnyAsync(ur => ur.RoleId == adminRoleId);
        }

        private static bool SetupCodeMatches(string? supplied, string configured)
        {
            if (string.IsNullOrEmpty(supplied)) return false;
            var actual = SHA256.HashData(Encoding.UTF8.GetBytes(supplied));
            var expected = SHA256.HashData(Encoding.UTF8.GetBytes(configured));
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }

        private async Task PrepareRegisterViewAsync()
        {
            ViewBag.CanRegisterAdmin = await CanRegisterFirstAdminAsync();
        }

        [HttpGet, AllowAnonymous]
        public async Task<IActionResult> Register()
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            await PrepareRegisterViewAsync();
            return View(new RegisterViewModel());
        }

        [HttpPost, AllowAnonymous, ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Home");

            await PrepareRegisterViewAsync();
            if (!ModelState.IsValid) return View(model);

            bool wantsAdmin = model.AccountType == "Admin";
            if (wantsAdmin)
            {
                var privateCode = _configuration["LocalAdminSignup:SetupCode"];
                if (ViewBag.CanRegisterAdmin != true ||
                    string.IsNullOrEmpty(privateCode) ||
                    !SetupCodeMatches(model.AdminSetupCode, privateCode))
                {
                    ModelState.AddModelError(nameof(model.AdminSetupCode),
                        "Administrator registration is unavailable or the setup code is incorrect.");
                    return View(model);
                }
            }

            var email = model.Email.Trim();
            var regNo = model.RegistrationNumber.Trim().ToUpperInvariant();

            if (await _userManager.FindByEmailAsync(email) != null)
            {
                ModelState.AddModelError(nameof(model.Email), "Email already registered.");
                return View(model);
            }

            if (await _context.Users.AnyAsync(u => u.RegistrationNumber == regNo))
            {
                ModelState.AddModelError(nameof(model.RegistrationNumber),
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

            // Serializable for the first-admin setup: concurrent attempts cannot
            // both successfully pass the no-existing-admin check.
            await using var transaction = await _context.Database.BeginTransactionAsync(
                wantsAdmin ? IsolationLevel.Serializable : IsolationLevel.ReadCommitted);

            try
            {
                if (wantsAdmin && !await CanRegisterFirstAdminAsync())
                {
                    await transaction.RollbackAsync();
                    ModelState.AddModelError("", "An administrator already exists.");
                    await PrepareRegisterViewAsync();
                    return View(model);
                }

                var result = await _userManager.CreateAsync(user, model.Password);
                if (!result.Succeeded)
                {
                    await transaction.RollbackAsync();
                    foreach (var error in result.Errors)
                        ModelState.AddModelError("", error.Description);
                    return View(model);
                }

                var role = await _userManager.AddToRoleAsync(
                    user, wantsAdmin ? "Admin" : "Student");

                if (!role.Succeeded)
                {
                    await transaction.RollbackAsync();
                    ModelState.AddModelError("", "Unable to assign the account role.");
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
            catch (Exception ex)
            {
                await transaction.RollbackAsync();
                _logger.LogError(ex, "Registration failed.");
                ModelState.AddModelError("", "Unable to create account. Try again.");
                return View(model);
            }

            await _signInManager.SignInAsync(user, false);
            TempData["SuccessMessage"] = wantsAdmin
                ? "Administrator account created successfully!"
                : "Account created successfully!";
            return RedirectToAction("Index", wantsAdmin ? "Admin" : "Home");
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