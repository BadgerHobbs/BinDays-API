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
	/// The collector has its own notice: it builds the dates from the council's published schedule, which includes its
	/// bank holiday changes, or passes on the council's own notice from the council's data. Nothing else is added.
	/// </summary>
	/// <remarks>
	/// Collectors don't read councils' festive announcements to move dates or list changes, as each council's page is
	/// laid out differently every year, and a misread page, or a change the council's lookup already includes, would
	/// show users a wrong date.
	/// </remarks>
	HandledByCollector,
}
