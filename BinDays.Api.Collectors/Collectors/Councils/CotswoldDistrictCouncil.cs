namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Cotswold District Council.
/// </summary>
internal sealed class CotswoldDistrictCouncil : PublicaCollectorBase, ICollector
{
	/// <inheritdoc/>
	public override string Name => "Cotswold District Council";

	/// <inheritdoc/>
	public override Uri WebsiteUrl => new("https://www.cotswold.gov.uk/bins-and-recycling/check-your-collection-day/");

	/// <inheritdoc/>
	public override string GovUkId => "cotswold";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override string BaseUrl => "https://community.cotswold.gov.uk";

	/// <inheritdoc/>
	protected override string ClientCode => "CDC";

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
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
			Name = "Glass Recycling",
			Colour = BinColour.Black,
			Keys = [ "Black Recycling Box" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Paper Recycling",
			Colour = BinColour.Black,
			Keys = [ "Black Recycling Box" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Cardboard Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Plastics, Cans & Cartons Recycling",
			Colour = BinColour.White,
			Keys = [ "White Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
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
			Name = "Garden Waste (Brown Sacks)",
			Colour = BinColour.Brown,
			Keys = [ "Garden Sack" ],
			Type = BinType.Sack,
		},
	];
}
