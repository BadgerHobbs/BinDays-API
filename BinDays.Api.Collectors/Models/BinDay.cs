namespace BinDays.Api.Collectors.Models;

/// <summary>
/// Model which represents a bin day for a given collector.
/// </summary>
public sealed class BinDay
{
	/// <summary>
	/// Gets bin day date.
	/// </summary>
	required public DateOnly Date { get; init; }

	/// <summary>
	/// Gets bin day address.
	/// </summary>
	required public Address Address { get; init; }

	/// <summary>
	/// Gets bin day bins.
	/// </summary>
	required public IReadOnlyCollection<Bin> Bins { get; init; }

	/// <summary>
	/// Gets the holiday the bin day falls on (e.g. "Christmas Day"), or null if none. Councils rarely collect on these
	/// days and often move collections without updating their own lookup, so the date may be wrong.
	/// </summary>
	public string? Holiday { get; init; }
}
