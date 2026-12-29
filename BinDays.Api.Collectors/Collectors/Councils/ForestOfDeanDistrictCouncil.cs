namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Forest of Dean District Council.
/// </summary>
internal sealed class ForestOfDeanDistrictCouncil : PublicaCollectorBase, ICollector
{
	/// <inheritdoc/>
	public override string Name => "Forest of Dean District Council";

	/// <inheritdoc/>
	public override Uri WebsiteUrl => new("https://www.fdean.gov.uk/bins-and-recycling/check-your-collection-day/");

	/// <inheritdoc/>
	public override string GovUkId => "forest-of-dean";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override string BaseUrl => "https://community.fdean.gov.uk";

	/// <inheritdoc/>
	protected override string ClientCode => "FOD";

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Litre Refuse" ],
		},
		new()
		{
			Name = "General Waste (Beige Sacks)",
			Colour = new("Beige", "#D1AC75"),
			Keys = [ "Refuse Sack" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Plastics & Tins Recycling",
			Colour = BinColour.Green,
			Keys = [ "Green Recycling Box" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Glass & Textiles Recycling",
			Colour = BinColour.Green,
			Keys = [ "Green Recycling Box" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Black,
			Keys = [ "Food" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden Bin" ],
		},
		new()
		{
			Name = "Garden Waste (Green Sacks)",
			Colour = BinColour.Green,
			Keys = [ "Garden Sack" ],
			Type = BinType.Sack,
		},
	];
}
