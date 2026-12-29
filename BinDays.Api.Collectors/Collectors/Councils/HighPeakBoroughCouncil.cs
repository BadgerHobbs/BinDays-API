namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for High Peak Borough Council.
/// </summary>
internal sealed class HighPeakBoroughCouncil : PublicDashboardCollectorBase, ICollector
{
	/// <inheritdoc/>
	public override string Name => "High Peak Borough Council";

	/// <inheritdoc/>
	public override Uri WebsiteUrl => new("https://bins.highpeak.gov.uk/PublicDashboard");

	/// <inheritdoc/>
	public override string GovUkId => "high-peak";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys =
			[
				"Rubbish Standard",
				"Rubbish Communal",
			],
		},
		new()
		{
			Name = "General Waste (Black Sacks)",
			Colour = BinColour.Black,
			Keys = [ "Rubbish Alternative" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Brown,
			Keys =
			[
				"Recycling Standard",
				"Recycling Communal",
			],
		},
		new()
		{
			Name = "Mixed Recycling (White Bag)",
			Colour = BinColour.White,
			Keys = [ "Recycling Alternative" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys =
			[
				"Garden Standard",
				"Garden Communal",
			],
		},
		new()
		{
			Name = "Garden Waste (Compostable Bags)",
			Colour = BinColour.Any,
			Keys = [ "Garden Alternative" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food Standard" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Communal Food Waste",
			Colour = BinColour.Any,
			Keys = [ "Food Communal" ],
			Type = BinType.Container,
		},
	];
}
