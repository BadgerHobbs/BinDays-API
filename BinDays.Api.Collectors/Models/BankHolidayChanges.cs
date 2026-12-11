namespace BinDays.Api.Collectors.Models;

/// <summary>
/// How a collector's bin days handle collections that a council moves for bank holidays.
/// </summary>
public enum BankHolidayChanges
{
	/// <summary>
	/// Not confirmed. Over Christmas and New Year, users are reminded to check with their council.
	/// </summary>
	Unknown,

	/// <summary>
	/// The council's own lookup already includes its changes, confirmed for one Christmas (see
	/// <see cref="Collectors.ICollector.BankHolidayChangesConfirmedFor"/>). Over that Christmas and New Year, users are
	/// told the dates shown include the changes.
	/// </summary>
	InCouncilData,

	/// <summary>
	/// The collector moves collections to the dates the council publishes for them, or describes the council's changes,
	/// and returns its own notice. Dates are only moved from a published usual date to a published revised date, never
	/// inferred. If the collector returns no notice, users are reminded to check with their council.
	/// </summary>
	HandledByCollector,
}
