namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;

/// <summary>
/// Collector implementation for Worthing Borough Council.
/// </summary>
internal sealed class WorthingBoroughCouncil : AdurWorthingCollectorBase, ICollector
{
	/// <inheritdoc/>
	public override string Name => "Worthing Borough Council";

	/// <inheritdoc/>
	public override string GovUkId => "worthing";

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;
}
