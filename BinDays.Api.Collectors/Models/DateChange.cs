namespace BinDays.Api.Collectors.Models;

/// <summary>
/// Model which represents a collection the council has published as moving to a different date, such as over Christmas.
/// </summary>
public sealed class DateChange
{
	/// <summary>
	/// Gets the date the collection was scheduled for.
	/// </summary>
	required public DateOnly From { get; init; }

	/// <summary>
	/// Gets the date the council has moved the collection to.
	/// </summary>
	required public DateOnly To { get; init; }

	/// <summary>
	/// Gets the names of the bins that move, or null if every bin collected on the scheduled date moves.
	/// </summary>
	public IReadOnlyCollection<string>? Bins { get; init; }
}
