using System.ComponentModel.DataAnnotations;

namespace CampusFind.ViewModels
{
    public class RegisterViewModel
    {
        [Required]
        [RegularExpression("Student|Admin", ErrorMessage = "Select a valid account type.")]
        [Display(Name = "Account Type")]
        public string AccountType { get; set; } = "Student";

        [DataType(DataType.Password)]
        [Display(Name = "Administrator Setup Code")]
        public string? AdminSetupCode { get; set; }

        [Required(ErrorMessage = "Full name is required.")]
        [StringLength(100)]
        [Display(Name = "Full Name")]
        public string FullName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Registration number is required.")]
        [StringLength(30)]
        [RegularExpression(@"^[a-zA-Z0-9-]+$",
            ErrorMessage = "Enter a valid registration number.")]
        [Display(Name = "University Registration Number")]
        public string RegistrationNumber { get; set; } = string.Empty;

        [Required(ErrorMessage = "Department is required.")]
        [StringLength(100)]
        [Display(Name = "Branch / Department")]
        public string Department { get; set; } = string.Empty;

        [Required(ErrorMessage = "Email address is required.")]
        [EmailAddress(ErrorMessage = "Enter a valid email address.")]
        [StringLength(256)]
        [Display(Name = "Email Address")]
        public string Email { get; set; } = string.Empty;

        [Required(ErrorMessage = "Password is required.")]
        [StringLength(128, MinimumLength = 8,
            ErrorMessage = "Password must contain 8 to 128 characters.")]
        [DataType(DataType.Password)]
        public string Password { get; set; } = string.Empty;

        [Required(ErrorMessage = "Confirm your password.")]
        [DataType(DataType.Password)]
        [Compare(nameof(Password),
            ErrorMessage = "Passwords do not match.")]
        [Display(Name = "Confirm Password")]
        public string ConfirmPassword { get; set; } = string.Empty;
    }
}