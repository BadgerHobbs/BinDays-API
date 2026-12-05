namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Collector implementation for South Ayrshire Council.
/// </summary>
internal sealed class SouthAyrshireCouncil : MyBinsAppCollectorBase, ICollector, IHasDateChanges
{
	/// <inheritdoc/>
	public string Name => "South Ayrshire Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.south-ayrshire.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "south-ayrshire";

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
	/// <remarks>
	/// From the "Festive Period Collections" notice the council's MyBins App schedule returns, while the schedule itself
	/// still lists the usual dates. Brown bin collections also move ("Friday 25th December 2026 rescheduled to Thursday
	/// 24th December 2026"), but brown bins are removed over winter below.
	/// </remarks>
	public IReadOnlyCollection<DateChange> DateChanges =>
	[
		// "General Waste Collections Friday 25th December 2026 rescheduled to Saturday 26th December 2026", and
		// "Food Recycling Caddies ... Please present caddies by 05:45am on Saturday 26th December and Saturday 2nd January"
		new()
		{
			From = new(2026, 12, 25),
			To = new(2026, 12, 26),
			Bins = [ "General Waste", "Food Waste" ],
		},
		// "Friday 1st January 2027 rescheduled to Saturday 2nd January 2027"
		new()
		{
			From = new(2027, 1, 1),
			To = new(2027, 1, 2),
			Bins = [ "General Waste", "Food Waste" ],
		},
		// "Recycling Collections Friday 25th December 2026 rescheduled to Sunday 27th December 2026"
		new()
		{
			From = new(2026, 12, 25),
			To = new(2026, 12, 27),
			Bins = [ "Recycling", "Paper and Cardboard", "Glass" ],
		},
		// "Friday 1st January 2027 rescheduled to Sunday 3rd January 2027"
		new()
		{
			From = new(2027, 1, 1),
			To = new(2027, 1, 3),
			Bins = [ "Recycling", "Paper and Cardboard", "Glass" ],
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
