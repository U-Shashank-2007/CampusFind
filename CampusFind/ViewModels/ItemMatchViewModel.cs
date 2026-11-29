using CampusFind.Models;
namespace CampusFind.ViewModels;
public sealed class ItemMatchViewModel
{
    public Item SourceItem { get; init; } = null!;
    public IReadOnlyList<ItemMatchResult> Matches { get; init; } = Array.Empty<ItemMatchResult>();
}
public sealed class ItemMatchResult
{
    public Item Item { get; init; } = null!;
    public int Score { get; init; }
    public string Explanation { get; init; } = "";
}
