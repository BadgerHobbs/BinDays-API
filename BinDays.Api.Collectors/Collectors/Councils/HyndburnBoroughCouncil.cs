namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Hyndburn Borough Council.
/// </summary>
internal sealed class HyndburnBoroughCouncil : ITouchVisionCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Hyndburn Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.hyndburnbc.gov.uk/rubbish-recycle-waste/");

	/// <inheritdoc/>
	public override string GovUkId => "hyndburn";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override int ClientId => 157;

	/// <inheritdoc/>
	protected override int CouncilId => 34508;

	/// <inheritdoc/>
	protected override string ApiBaseUrl => "https://itouchvision.app/portal/itouchvision/";

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = ["REFUSE"],
		},
		new()
		{
			Name = "Glass, Cans & Plastics Recycling",
			Colour = BinColour.Blue,
			Keys = ["RECYCLING - BLUE"],
		},
		new()
		{
			Name = "Paper & Cardboard Recycling",
			Colour = BinColour.Brown,
			Keys = ["RECYCLING - BROWN"],
		},
		// The council collects food waste every week, alongside whichever of these bins is due.
		new()
		{
			Name = "Food Waste",
			Colour = new("Silver", "#C0C0C0"),
			Keys = ["REFUSE", "RECYCLING - BLUE", "RECYCLING - BROWN"],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = ["RECYCLING - GREEN"],
		},
	];
}
