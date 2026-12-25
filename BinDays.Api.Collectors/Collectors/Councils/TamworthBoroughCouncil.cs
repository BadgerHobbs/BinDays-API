namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;

/// <summary>
/// Collector implementation for Tamworth Borough Council.
/// </summary>
internal sealed class TamworthBoroughCouncil : LichfieldTamworthCollectorBase, ICollector
{
	/// <inheritdoc/>
	public override string Name => "Tamworth Borough Council";

	/// <inheritdoc/>
	public override string GovUkId => "tamworth";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override Bin GardenWasteBin => new()
	{
		Name = "Garden Waste",
		Colour = BinColour.Green,
		Keys = ["Green Bin"],
	};
}
