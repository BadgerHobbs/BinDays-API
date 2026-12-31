namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;

/// <summary>
/// Collector implementation for Lichfield District Council.
/// </summary>
internal sealed class LichfieldDistrictCouncil : LichfieldTamworthCollectorBase, ICollector
{
	/// <inheritdoc/>
	public override string Name => "Lichfield District Council";

	/// <inheritdoc/>
	public override string GovUkId => "lichfield";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override Bin GardenWasteBin => new()
	{
		Name = "Garden Waste",
		Colour = BinColour.Brown,
		Keys = ["Brown Bin"],
	};
}
