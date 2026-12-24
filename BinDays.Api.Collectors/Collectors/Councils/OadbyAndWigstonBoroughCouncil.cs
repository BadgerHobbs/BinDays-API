namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;

/// <summary>
/// Collector implementation for Oadby and Wigston Borough Council.
/// </summary>
internal sealed class OadbyAndWigstonBoroughCouncil : MyLocationCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Oadby and Wigston Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://my.oadby-wigston.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "oadby-and-wigston";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;

	/// <inheritdoc/>
	protected override string BaseUrl => "https://my.oadby-wigston.gov.uk";

	/// <inheritdoc/>
	protected override string DateFormat => "dddd d MMM";

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Refuse" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Brown,
			Keys = [ "Recycling" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "Food waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden waste" ],
		},
	];

	/// <inheritdoc/>
	public override GetBinDaysResponse GetBinDays(Address address, ClientSideResponse? clientSideResponse)
	{
		var getBinDaysResponse = base.GetBinDays(address, clientSideResponse);

		// The page has no collection dates section when the council has no collections for the address, but still shows
		// the address
		if (
			getBinDaysResponse.BinDays?.Count == 0
			&& (!clientSideResponse!.Content.Contains("Your location is:", StringComparison.Ordinal)
				|| clientSideResponse.Content.Contains("refusecollectiondates", StringComparison.Ordinal))
		)
		{
			throw new InvalidOperationException("Unexpected collection dates page.");
		}

		return getBinDaysResponse;
	}
}
