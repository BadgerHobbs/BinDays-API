namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Test Valley Borough Council.
/// </summary>
internal sealed class TestValleyBoroughCouncil : ITouchVisionCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Test Valley Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://testvalley.gov.uk/wasteandrecycling/when-are-my-bins-collected");

	/// <inheritdoc/>
	public override string GovUkId => "test-valley";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	protected override int ClientId => 94;

	/// <inheritdoc/>
	protected override int CouncilId => 390;

	/// <inheritdoc/>
	protected override string ApiBaseUrl => "https://iweb.itouchvision.com/portal/itouchvision/";

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = ["Household Waste"],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Brown,
			Keys = ["Recycling"],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = ["Food Waste"],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = ["Garden Waste"],
		},
	];
}
