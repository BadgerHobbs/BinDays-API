namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Fenland District Council.
/// </summary>
internal sealed class FenlandDistrictCouncil : PublicDashboardCollectorBase, ICollector
{
	/// <inheritdoc/>
	public override string Name => "Fenland District Council";

	/// <inheritdoc/>
	public override Uri WebsiteUrl => new("https://yourbins.fenland.gov.uk/PublicDashboard");

	/// <inheritdoc/>
	public override string GovUkId => "fenland";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Green,
			Keys = [ "GENERAL" ],
		},
		new()
		{
			Name = "General Waste (Sacks)",
			Colour = BinColour.Any,
			Keys = [ "REFUSE SACK" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys =
			[
				"RECYCLING Standard",
				"RECYCLING Communal",
			],
		},
		new()
		{
			Name = "Mixed Recycling (Clear Sacks)",
			Colour = BinColour.Clear,
			Keys = [ "RECYCLING Alternative" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "GARDEN Standard" ],
		},
		new()
		{
			Name = "Garden Waste (Paper Sacks)",
			Colour = BinColour.Any,
			Keys =
			[
				"GARDEN Alternative",
				"GARDEN SACK",
			],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "FOOD WASTE" ],
			Type = BinType.Caddy,
		},
	];
}
