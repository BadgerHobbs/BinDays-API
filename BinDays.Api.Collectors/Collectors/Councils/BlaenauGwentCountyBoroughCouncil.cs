namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Blaenau Gwent County Borough Council.
/// </summary>
internal sealed class BlaenauGwentCountyBoroughCouncil : ITouchVisionCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Blaenau Gwent County Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.blaenau-gwent.gov.uk/en/resident/waste-recycling/");

	/// <inheritdoc/>
	public override string GovUkId => "blaenau-gwent";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override int ClientId => 106;

	/// <inheritdoc/>
	protected override int CouncilId => 35;

	/// <inheritdoc/>
	protected override string ApiBaseUrl => "https://iweb.itouchvision.com/portal/itouchvision/";

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = ["Refuse Bin"],
		},
		new()
		{
			Name = "Paper Recycling",
			Colour = BinColour.Blue,
			Keys = ["Recycling collection"],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Metals, Plastics & Cartons Recycling",
			Colour = BinColour.Red,
			Keys = ["Recycling collection"],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Green,
			Keys = ["Recycling collection"],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Cardboard Recycling",
			Colour = BinColour.White,
			Keys = ["Recycling collection"],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = ["Recycling collection"],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = ["Green", "Garden"],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Nappy & Hygiene Waste",
			Colour = BinColour.Yellow,
			Keys = ["Nappy", "Hygiene"],
			Type = BinType.Sack,
		},
	];
}
