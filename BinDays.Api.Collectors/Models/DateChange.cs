namespace BinDays.Api.Collectors.Models;

/// <summary>
/// Model which represents a collection the council has published as moving to a different date, such as over Christmas.
/// </summary>
/// <remarks>
/// Collectors pass these to <c>ProcessingUtilities.ProcessBinDays</c>, whether written into the collector or read from
/// the council's own page. Only use dates the council has published, quoting where each comes from, and remove written
/// ones once they have passed. A revised date must never also be a scheduled date in the same list, so that a council
/// later correcting its own lookup can never cause a collection to be moved twice.
/// </remarks>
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
