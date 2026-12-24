namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;

/// <summary>
/// Collector implementation for South Cambridgeshire District Council.
/// </summary>
internal sealed class SouthCambridgeshireDistrictCouncil : GreaterCambridgeCollectorBase, ICollector
{
	/// <inheritdoc/>
	public override string Name => "South Cambridgeshire District Council";

	/// <inheritdoc/>
	public override Uri WebsiteUrl => new("https://www.scambs.gov.uk");

	/// <inheritdoc/>
	public override string GovUkId => "south-cambridgeshire";

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;
}
