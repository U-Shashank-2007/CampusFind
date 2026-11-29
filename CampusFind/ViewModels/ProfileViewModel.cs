using System.ComponentModel.DataAnnotations;

namespace CampusFind.ViewModels
{
    public class ProfileViewModel
    {
        [Required, StringLength(100)]
        [Display(Name = "Full Name")]
        public string FullName { get; set; } = "";

        [Required, StringLength(100)]
        public string Department { get; set; } = "";

        public string Email { get; set; } = "";
        public string RegistrationNumber { get; set; } = "";
        public DateTime CreatedAt { get; set; }
    }
}