using System.ComponentModel.DataAnnotations;

namespace CampusFind.Models
{
    public class ItemClaim
    {
        public int Id { get; set; }

        public int ItemId { get; set; }
        public Item? Item { get; set; }

        [Required]
        public string ClaimantId { get; set; } = "";
        public ApplicationUser? Claimant { get; set; }

        [Required, StringLength(1000, MinimumLength = 20)]
        public string Evidence { get; set; } = "";

        [StringLength(20)]
        public string Status { get; set; } = "Pending";

        [StringLength(500)]
        public string? AdminRemarks { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? ReviewedAt { get; set; }
    }
}