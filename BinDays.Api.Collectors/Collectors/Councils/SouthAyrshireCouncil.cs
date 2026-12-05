namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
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

	/// <summary>
	/// Revised general waste and food caddy dates the council has published for Christmas 2026 and New Year 2027,
	/// keyed by the scheduled date.
	/// </summary>
	/// <remarks>
	/// Published in the "Festive Period Collections" notice the MyBins App schedule returns, while the schedule itself
	/// still lists the scheduled dates. Brown bins also move, but are removed over winter anyway.
	/// </remarks>
	private static readonly IReadOnlyDictionary<DateOnly, DateOnly> _saturdayRevisedCollectionDates = new Dictionary<DateOnly, DateOnly>
	{
		{ new(2026, 12, 25), new(2026, 12, 26) },
		{ new(2027, 1, 1), new(2027, 1, 2) },
	};

	/// <summary>
	/// Revised recycling dates the council has published for Christmas 2026 and New Year 2027, keyed by the scheduled date.
	/// </summary>
	private static readonly IReadOnlyDictionary<DateOnly, DateOnly> _sundayRevisedCollectionDates = new Dictionary<DateOnly, DateOnly>
	{
		{ new(2026, 12, 25), new(2026, 12, 27) },
		{ new(2027, 1, 1), new(2027, 1, 3) },
	};

	/// <inheritdoc/>
	public new GetBinDaysResponse GetBinDays(Address address, ClientSideResponse? clientSideResponse)
	{
		var response = base.GetBinDays(address, clientSideResponse);

		if (response.BinDays != null)
		{
			// Move collections to the council's revised festive dates, which differ by bin.
			var rescheduledBinDays = ProcessingUtilities.RescheduleBinDays(response.BinDays, (date, bin) =>
				bin.Name is "General Waste" or "Food Waste"
					? _saturdayRevisedCollectionDates.GetValueOrDefault(date, date)
					: _sundayRevisedCollectionDates.GetValueOrDefault(date, date)
			);

			// Filter out Brown Bin collections during winter months (December, January, February), as these are
			// by booking only. Bin days are already merged by date, so only the Brown Bin itself is removed.
			var filteredBinDays = rescheduledBinDays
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
