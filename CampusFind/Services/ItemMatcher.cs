using CampusFind.Models;
using CampusFind.ViewModels;
using System.Text.RegularExpressions;

namespace CampusFind.Services;
public static class ItemMatcher
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "with", "from", "this", "that", "lost", "found", "item",
        "near", "some", "was", "has", "are", "there", "have", "please"
    };

    public static ItemMatchResult? Compare(Item source, Item candidate)
    {
        if (source.Id == candidate.Id || source.ItemType == candidate.ItemType ||
            !string.Equals(source.Category, candidate.Category, StringComparison.OrdinalIgnoreCase))
            return null;
        double name = Similarity(source.ItemName, candidate.ItemName);
        double details = Similarity(source.Description, candidate.Description);
        if (name == 0 && details == 0) return null;
        double location = Similarity(source.Location, candidate.Location);
        double days = Math.Abs((source.IncidentDate.Date - candidate.IncidentDate.Date).TotalDays);
        double date = days <= 3 ? 10 : days <= 7 ? 7 : days <= 30 ? 4 : 0;
        int score = (int)Math.Round(25 + name * 35 + details * 20 + location * 10 + date);
        if (score < 45) return null;
        var reasons = new List<string> { "Same category" };
        if (name >= 0.5) reasons.Add("Similar item name");
        if (details >= 0.3) reasons.Add("Overlapping description");
        if (location >= 0.4) reasons.Add("Similar location");
        if (days <= 7) reasons.Add("Close incident dates");
        return new ItemMatchResult { Item = candidate, Score = score, Explanation = string.Join(" • ", reasons) };
    }
    private static double Similarity(string? first, string? second)
    {
        HashSet<string> left = Tokens(first), right = Tokens(second);
        if (left.Count == 0 || right.Count == 0) return 0;
        int overlap = left.Intersect(right).Count();
        return 2.0 * overlap / (left.Count + right.Count);
    }
    private static HashSet<string> Tokens(string? text) =>
        Regex.Matches(text ?? "", @"[\p{L}\p{N}]+")
            .Cast<Match>()
            .Select(m => m.Value.ToLowerInvariant())
            .Where(word => word.Length > 2 && !StopWords.Contains(word))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
