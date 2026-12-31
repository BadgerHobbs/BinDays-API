namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Epsom and Ewell Borough Council.
/// </summary>
internal sealed class EpsomAndEwellBoroughCouncil : ITouchVisionCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Epsom and Ewell Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.epsom-ewell.gov.uk/residents/recycling-and-waste");

	/// <inheritdoc/>
	public override string GovUkId => "epsom-and-ewell";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override int ClientId => 138;

	/// <inheritdoc/>
	protected override int CouncilId => 140;

	/// <inheritdoc/>
	protected override string ApiBaseUrl => "https://iweb.itouchvision.com/portal/itouchvision/";

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = ["Refuse and Glass"],
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Green,
			Keys = ["Refuse and Glass"],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Green,
			Keys = ["Recycling and Food"],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = ["Recycling and Food"],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = ["Garden"],
		},
	];
}
