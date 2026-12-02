using CampusFind.Models;
using CampusFind.Services;

var date = new DateTime(2026, 11, 21);
Item lost = new() { Id = 1, ItemType = "Lost", Category = "Bags", ItemName = "Black backpack", Description = "Navy blue strip on side", Location = "Block 34", IncidentDate = date };
Item found = new() { Id = 2, ItemType = "Found", Category = "Bags", ItemName = "Black backpack", Description = "Navy blue strip on side", Location = "Block 34", IncidentDate = date.AddDays(1) };
Check(ItemMatcher.Compare(lost, found)?.Score >= 90, "Relevant report should rank highly");
Check(ItemMatcher.Compare(lost, new Item { Id = 3, ItemType = "Found", Category = "Electronics", ItemName = "Black backpack", Description = found.Description, Location = found.Location, IncidentDate = date }) == null, "Unrelated categories must not match");
Check(ItemMatcher.Compare(lost, new Item { Id = 4, ItemType = "Found", Category = "Bags", ItemName = "Red shoes", Description = "White laces", Location = "Block 34", IncidentDate = date }) == null, "No shared identifying words must not match");
Check(ItemMatcher.Compare(lost, lost) == null, "Cannot match a report with itself");
Item earbudsLost = new() { Id = 10, ItemType = "Lost", Category = "Electronics",
    ItemName = "BoAt Earbuds", Description = "Black wireless earbuds", Location = "32 block",
    IncidentDate = new DateTime(2026, 11, 15), Status = "Pending" };
Item earbudsFound = new() { Id = 11, ItemType = "Found", Category = "Electronics",
    ItemName = "Bolt Earbuds", Description = "Black wireless earbuds", Location = "32 block 5th floor",
    IncidentDate = new DateTime(2026, 11, 24), Status = "Pending" };
Check(ItemMatcher.Compare(earbudsLost, earbudsFound) != null,
    "Earbuds with slightly different names must appear as a possible match, even when Pending");
Console.WriteLine("All CampusFind matching checks passed.");

static void Check(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
