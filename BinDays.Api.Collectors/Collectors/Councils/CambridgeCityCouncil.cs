namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;

/// <summary>
/// Collector implementation for Cambridge City Council.
/// </summary>
internal sealed class CambridgeCityCouncil : GreaterCambridgeCollectorBase, ICollector
{
	/// <inheritdoc/>
	public override string Name => "Cambridge City Council";

	/// <inheritdoc/>
	public override Uri WebsiteUrl => new("https://www.greatercambridgewaste.org/find-your-bin-collection-day");

	/// <inheritdoc/>
	public override string GovUkId => "cambridge";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;
}
