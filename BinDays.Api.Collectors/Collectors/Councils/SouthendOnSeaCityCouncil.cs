namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Southend-on-Sea City Council.
/// </summary>
internal sealed class SouthendOnSeaCityCouncil : Cloud9CollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Southend-on-Sea City Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.southend.gov.uk/recycling-waste-0/collection-days-delivery-dates-getting-additional-sacks");

	/// <inheritdoc/>
	public override string GovUkId => "southend-on-sea";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override string ClientId => "southend";

	/// <inheritdoc/>
	/// <remarks>
	/// Most homes have wheeled bins, and the rest have sacks and a box or communal bins. "Refuse Bin" also matches the
	/// "Communal Refuse Bin" of blocks of flats.
	/// </remarks>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Refuse Bin" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Black Refuse Sacks" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Glass, Cans & Plastics Recycling",
			Colour = BinColour.Pink,
			Keys = [ "Pink Lid Recycling Bin" ],
		},
		new()
		{
			Name = "Glass, Cans & Plastics Recycling",
			Colour = BinColour.Pink,
			Keys = [ "Pink Recycling Sacks" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Lid Recycling Bin" ],
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling Box" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Communal Recycling",
			Colour = BinColour.Orange,
			Keys = [ "Communal Recycling Bin" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Blue,
			Keys = [ "Food Caddy" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden Waste" ],
		},
	];
}
