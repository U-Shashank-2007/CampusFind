using CampusFind.Models;

namespace CampusFind.ViewModels;

public sealed class AdminMatchReviewViewModel
{
    public IReadOnlyList<AdminMatchPair> Matches { get; init; } = Array.Empty<AdminMatchPair>();
    public int PendingReports { get; init; }
    public int VerifiedReports { get; init; }
}

public sealed class AdminMatchPair
{
    public Item Lost { get; init; } = null!;
    public Item Found { get; init; } = null!;
    public int Score { get; init; }
    public string Explanation { get; init; } = "";
    public bool ReadyForReview => Lost.Status == "Verified" &&
        Found.Status == "Verified" && !string.IsNullOrWhiteSpace(Lost.OwnerId) &&
        !string.IsNullOrWhiteSpace(Found.OwnerId) && Lost.OwnerId != Found.OwnerId;
}
