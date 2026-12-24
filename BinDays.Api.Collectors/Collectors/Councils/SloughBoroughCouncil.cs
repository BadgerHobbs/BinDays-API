namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Slough Borough Council.
/// </summary>
internal sealed class SloughBoroughCouncil : PublicDashboardCollectorBase, ICollector
{
	/// <inheritdoc/>
	public override string Name => "Slough Borough Council";

	/// <inheritdoc/>
	public override Uri WebsiteUrl => new("https://waste.slough.gov.uk/PublicDashboard");

	/// <inheritdoc/>
	public override string GovUkId => "slough";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;

	/// <inheritdoc/>
	/// <remarks>
	/// The dashboard has no entries for food waste, which the council collects from every home each week, on the same day as
	/// the grey and red bins. Flats with large shared bins have shared food waste bins, and other homes have their own caddy.
	/// </remarks>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = [ "Empty Waste" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Red,
			Keys = [ "Empty Recycling" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Empty Garden" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = new("Silver", "#C0C0C0"),
			Keys =
			[
				"Empty Waste 180L",
				"Empty Waste 240L",
				"Empty Recycling 240L",
				"Empty Recycling 360L",
			],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Communal Food Waste",
			Colour = BinColour.Any,
			Keys =
			[
				"Empty Waste 360L",
				"Empty Waste 770L",
				"Empty Waste 1100L",
				"Empty Recycling 770L",
				"Empty Recycling 1100L",
			],
			Type = BinType.Container,
		},
	];
}
