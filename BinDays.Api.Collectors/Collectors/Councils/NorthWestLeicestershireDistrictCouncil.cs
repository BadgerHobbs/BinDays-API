namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for North West Leicestershire District Council.
/// </summary>
internal sealed class NorthWestLeicestershireDistrictCouncil : MyLocationCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "North West Leicestershire District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.nwleics.gov.uk/pages/when_is_my_next_bin_collection");

	/// <inheritdoc/>
	public override string GovUkId => "north-west-leicestershire";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override string BaseUrl => "https://my.nwleics.gov.uk";

	/// <inheritdoc/>
	protected override string DateFormat => "ddd d MMM";

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Refuse" ],
		},
		new()
		{
			Name = "Glass, Cans & Plastics",
			Colour = BinColour.Red,
			Keys = [ "Red Box" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Paper Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Bag" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Cardboard Recycling",
			Colour = BinColour.Yellow,
			Keys = [ "Yellow Bag" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Plastic Bags & Wrapping",
			Colour = BinColour.Purple,
			Keys = [ "Purple Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "Food Waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden Waste" ],
		},
	];
}
