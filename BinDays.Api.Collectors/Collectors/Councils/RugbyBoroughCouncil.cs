namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Rugby Borough Council.
/// </summary>
internal sealed class RugbyBoroughCouncil : Cloud9CollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Rugby Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.rugby.gov.uk/check-your-next-bin-day");

	/// <inheritdoc/>
	public override string GovUkId => "rugby";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override string ClientId => "rugby";

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Black refuse bin" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue-lid recycling bin" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food caddy" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Green garden waste bin" ],
		},
	];
}
