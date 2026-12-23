using ErrorOr;

namespace Modular.Common;

public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public sealed record Paging(int Page, int PageSize, string? Search)
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    public const string LikeEscape = "\\";

    // For ILIKE with LikeEscape; null when there is nothing to search for.
    public string? LikePattern => Search is null ? null : $"%{Search
        .Replace(LikeEscape, @"\\", StringComparison.Ordinal)
        .Replace("%", @"\%", StringComparison.Ordinal)
        .Replace("_", @"\_", StringComparison.Ordinal)}%";

    public int Skip => (int)Math.Min((long)(Page - 1) * PageSize, int.MaxValue);

    public static ErrorOr<Paging> Create(int? page, int? pageSize, string? search)
    {
        Paging paging = new(page ?? 1, pageSize ?? DefaultPageSize, string.IsNullOrWhiteSpace(search) ? null : search.Trim());

        if (paging.Page < 1)
        {
            return Error.Validation("Paging.Page", "Page must be at least 1.");
        }

        if (paging.PageSize is < 1 or > MaxPageSize)
        {
            return Error.Validation("Paging.PageSize", $"Page size must be from 1 to {MaxPageSize}.");
        }

        return paging;
    }
}
