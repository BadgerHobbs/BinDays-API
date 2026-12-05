namespace BinDays.Api.Collectors.Collectors;

using BinDays.Api.Collectors.Models;

/// <summary>
/// Interface for a collector whose council has published collection date changes (such as for bank holidays) that its
/// own lookup does not show. The changes are applied to the collector's bin days by the collector service.
/// </summary>
/// <remarks>
/// Only add a change the council has published, quoting the page or notice it comes from, and remove it once the date
/// has passed. A revised date must never also be a scheduled date in the same list, so that a council later
/// correcting its own lookup can never cause a collection to be moved twice.
/// </remarks>
public interface IHasDateChanges
{
	/// <summary>
	/// Gets the collection date changes the council has published.
	/// </summary>
	public IReadOnlyCollection<DateChange> DateChanges { get; }
}
