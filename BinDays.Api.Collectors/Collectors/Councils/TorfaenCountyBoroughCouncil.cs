namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Torfaen County Borough Council.
/// </summary>
internal sealed class TorfaenCountyBoroughCouncil : ITouchVisionCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Torfaen County Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.torfaen.gov.uk/en/bins-recycling-streets/bin-collection-days");

	/// <inheritdoc/>
	public override string GovUkId => "torfaen";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override int ClientId => 80;

	/// <inheritdoc/>
	protected override int CouncilId => 397;

	/// <inheritdoc/>
	protected override string ApiBaseUrl => "https://iweb.itouchvision.com/portal/itouchvision/";

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Purple,
			Keys = ["PURPLE LIDDED BIN"],
		},
		new()
		{
			Name = "Cardboard & Paper Recycling",
			Colour = BinColour.Blue,
			Keys = ["RECYCLING & FOOD"],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Plastics, Cans & Cartons Recycling",
			Colour = BinColour.Red,
			Keys = ["RECYCLING & FOOD"],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Glass, Textiles & Batteries Recycling",
			Colour = BinColour.Black,
			Keys = ["RECYCLING & FOOD"],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = ["RECYCLING & FOOD"],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = ["GREEN"],
		},
		new()
		{
			Name = "Nappy & Hygiene Waste",
			Colour = BinColour.Yellow,
			Keys = ["YELLOW"],
			Type = BinType.Bag,
		},
	];
}
