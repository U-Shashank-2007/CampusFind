using CampusFind.Models;

namespace CampusFind.ViewModels
{
    public class AdminDashboardViewModel
    {
        public int TotalUsers { get; set; }
        public int TotalItems { get; set; }
        public int LostItems { get; set; }
        public int FoundItems { get; set; }
        public int PendingItems { get; set; }
        public int ResolvedItems { get; set; }

        public List<Item> RecentItems { get; set; } = new();
    }
}