namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Staffordshire Moorlands District Council.
/// </summary>
internal sealed class StaffordshireMoorlandsDistrictCouncil : PublicDashboardCollectorBase, ICollector
{
	/// <inheritdoc/>
	public override string Name => "Staffordshire Moorlands District Council";

	/// <inheritdoc/>
	public override Uri WebsiteUrl => new("https://bins.staffsmoorlands.gov.uk/PublicDashboard");

	/// <inheritdoc/>
	public override string GovUkId => "staffordshire-moorlands";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Blue,
			Keys =
			[
				"Rubbish Standard",
				"Rubbish Communal",
			],
		},
		new()
		{
			Name = "General Waste (Blue Bags)",
			Colour = BinColour.Blue,
			Keys = [ "Rubbish Alternative" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Grey,
			Keys =
			[
				"Recycling Standard",
				"Recycling Communal",
			],
		},
		new()
		{
			Name = "Mixed Recycling (Box)",
			Colour = BinColour.Black,
			Keys = [ "Recycling Alternative" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys =
			[
				"Garden Standard",
				"Garden Communal",
			],
		},
		new()
		{
			Name = "Garden Waste (Paper Sacks)",
			Colour = BinColour.Any,
			Keys = [ "Garden Alternative" ],
			Type = BinType.Sack,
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
