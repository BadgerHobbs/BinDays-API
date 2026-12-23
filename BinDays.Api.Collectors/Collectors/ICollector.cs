namespace BinDays.Api.Collectors.Collectors;

using BinDays.Api.Collectors.Models;

/// <summary>
/// Interface for a collector.
/// </summary>
public interface ICollector
{
	/// <summary>
	/// Gets the name of the collector.
	/// </summary>
	public string Name { get; }

	/// <summary>
	/// Gets the website url of the collector.
	/// </summary>
	public Uri WebsiteUrl { get; }

	/// <summary>
	/// Gets the gov.uk id of the collector.
	/// </summary>
	public string GovUkId { get; }

	/// <summary>
	/// Gets the gov.uk url of the collector.
	/// </summary>
	public Uri GovUkUrl { get; }

	/// <summary>
	/// Gets the version of this collector, incremented when a breaking change is made (e.g. address UID format).
	/// </summary>
	public int Version { get; }

	/// <summary>
	/// Gets how the collector's bin days handle collections that the council moves for bank holidays.
	/// </summary>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.Unknown;

	/// <summary>
	/// Gets the year of the Christmas that <see cref="BankHolidayChanges.InCouncilData"/> was confirmed for, or null if
	/// it hasn't been. A confirmation only holds for that Christmas, as a council's lookup can change from year to year.
	/// </summary>
	public int? BankHolidayChangesConfirmedFor => null;

	/// <summary>
	/// Gets the last date the collector is in preview, or null if it has none. Until then, the app tells users that
	/// residents haven't checked it yet, and asks them to compare their bins with the council's website.
	/// </summary>
	/// <remarks>
	/// The app checks the date, so the preview ends by itself and a date in the past can be left in place. It is also
	/// returned with every bin days response (see <see cref="GetBinDaysResponse.PreviewUntil"/>), so changing or
	/// removing it reaches users who have already added an address the next time their app refreshes.
	/// </remarks>
	public DateOnly? PreviewUntil => null;

	/// <summary>
	/// Gets the addresses for a given postcode, potentially requiring multiple steps via client-side responses.
	/// </summary>
	/// <param name="postcode">The postcode to search for.</param>
	/// <param name="clientSideResponse">The response from a previous client-side request, if applicable.</param>
	/// <returns>The response containing either the next client-side request to make or the addresses.</returns>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse);

	/// <summary>
	/// Gets the bin collection days for a given address, potentially requiring multiple steps via client-side responses.
	/// </summary>
	/// <param name="address">The address to get bin days for.</param>
	/// <param name="clientSideResponse">The response from a previous client-side request, if applicable.</param>
	/// <returns>The response containing either the next client-side request to make or the bin days.</returns>
	public GetBinDaysResponse GetBinDays(Address address, ClientSideResponse? clientSideResponse);
}
