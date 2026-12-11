namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Collector implementation for South Ayrshire Council.
/// </summary>
internal sealed class SouthAyrshireCouncil : MyBinsAppCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "South Ayrshire Council";

	/// <inheritdoc/>
	public override Uri WebsiteUrl => new("https://www.south-ayrshire.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "south-ayrshire";

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.HandledByCollector;

	/// <inheritdoc/>
	protected override int AuthorityId => 28;

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes =>
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Green,
			Type = BinType.Bin,
			Keys = [ "Green Bin" ],
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Blue,
			Type = BinType.Bin,
			Keys = [ "Blue Bin" ],
		},
		new()
		{
			Name = "Paper and Cardboard",
			Colour = BinColour.Grey,
			Type = BinType.Bin,
			Keys = [ "Grey Bin" ],
		},
		new()
		{
			Name = "Glass",
			Colour = BinColour.Purple,
			Type = BinType.Bin,
			Keys = [ "Purple Bin" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Type = BinType.Bin,
			Keys = [ "Brown Bin" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Type = BinType.Caddy,
			Keys = [ "Food Caddy" ],
		},
	];

	/// <inheritdoc/>
	public new GetBinDaysResponse GetBinDays(Address address, ClientSideResponse? clientSideResponse)
	{
		var response = base.GetBinDays(address, clientSideResponse);

		// Filter out Brown Bin collections during winter months (December, January, February), as these are
		// by booking only. Bin days are already merged by date, so only the Brown Bin itself is removed.
		if (response.BinDays != null)
		{
			var filteredBinDays = response.BinDays
				.Select(binDay => binDay.Date.Month is 12 or 1 or 2 ? RemoveGardenWaste(binDay) : binDay)
				.Where(binDay => binDay.Bins.Count > 0);

			return new GetBinDaysResponse
			{
				BinDays = [.. filteredBinDays],
				NextClientSideRequest = response.NextClientSideRequest,
				Notices = response.Notices,
			};
		}

		return response;
	}

	/// <summary>
	/// Removes the garden waste bin from a bin day, keeping any other bins collected on the same date.
	/// </summary>
	/// <param name="binDay">The bin day to remove the garden waste bin from.</param>
	/// <returns>The bin day without the garden waste bin.</returns>
	private static BinDay RemoveGardenWaste(BinDay binDay)
	{
		return new BinDay
		{
			Date = binDay.Date,
			Address = binDay.Address,
			Bins = [.. binDay.Bins.Where(bin => bin.Name != "Garden Waste")],
		};
	}
}
