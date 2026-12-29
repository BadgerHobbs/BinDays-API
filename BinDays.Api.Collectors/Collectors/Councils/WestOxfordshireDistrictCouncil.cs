namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for West Oxfordshire District Council.
/// </summary>
internal sealed class WestOxfordshireDistrictCouncil : PublicaCollectorBase, ICollector
{
	/// <inheritdoc/>
	public override string Name => "West Oxfordshire District Council";

	/// <inheritdoc/>
	public override Uri WebsiteUrl => new("https://www.westoxon.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "west-oxfordshire";

	/// <inheritdoc/>
	protected override string BaseUrl => "https://community.westoxon.gov.uk";

	/// <inheritdoc/>
	protected override string ClientCode => "WOD";

	/// <inheritdoc/>
	protected override int AddressPageSize => 50;

	/// <inheritdoc/>
	protected override bool RequiresResultsTable => false;

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General waste",
			Colour = BinColour.Grey,
			Keys = [ "Refuse" ],
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Blue,
			Keys = [ "240 Litre Recycling", "360 Litre Recycling", "Black Recycling Box" ],
		},
		new()
		{
			Name = "Food waste",
			Colour = BinColour.Brown,
			Keys = [ "Food" ],
		},
		new()
		{
			Name = "Garden waste",
			Colour = BinColour.Green,
			Keys = [ "Garden" ],
		},
	];
}
