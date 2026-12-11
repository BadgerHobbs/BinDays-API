namespace BinDays.Api.Services;

using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;

/// <summary>
/// Adds a temporary notice over Christmas and New Year for councils whose festive collection changes haven't been
/// confirmed.
/// </summary>
/// <remarks>
/// Many councils move collections over Christmas and New Year. For most, BinDays has confirmed that the dates shown
/// are right, or the collector applies or describes the council's changes. For the councils listed here it hasn't
/// yet: the council hasn't published its changes, they are unclear, or its lookup doesn't reach the holidays yet. The
/// list is temporary, and councils come off it as the weekly bank holiday sweep confirms them (see issue #1173).
/// </remarks>
internal static class FestiveNotice
{
	/// <summary>
	/// The gov.uk IDs of the councils whose festive collection changes haven't been confirmed.
	/// </summary>
	private static readonly HashSet<string> _unconfirmedGovUkIds =
	[
		"aberdeen", // Aberdeen City Council
		"aberdeenshire", // Aberdeenshire Council
		"antrim-newtownabbey", // Antrim and Newtownabbey Borough Council
		"barking-and-dagenham", // Barking and Dagenham Council
		"barnsley", // Barnsley Metropolitan Borough Council
		"bath-and-north-east-somerset", // Bath and North East Somerset Council
		"bolsover", // Bolsover District Council
		"bolton", // Bolton Metropolitan Borough Council
		"bradford", // Bradford Council
		"bridgend", // Bridgend County Borough Council
		"bristol", // Bristol City Council
		"broadland", // Broadland District Council
		"bromsgrove", // Bromsgrove District Council
		"broxtowe", // Broxtowe Borough Council
		"buckinghamshire", // Buckinghamshire Council
		"bury", // Bury Metropolitan Borough Council
		"caerphilly", // Caerphilly County Borough Council
		"camden", // London Borough of Camden
		"cardiff", // City of Cardiff Council
		"central-bedfordshire", // Central Bedfordshire Council
		"cherwell", // Cherwell District Council
		"chorley", // Chorley Council
		"conwy", // Conwy County Borough Council
		"cornwall", // Cornwall Council
		"county-durham", // Durham County Council
		"coventry", // Coventry City Council
		"croydon", // London Borough of Croydon
		"doncaster", // Doncaster Metropolitan Borough Council
		"dorset", // Dorset Council
		"dumfries-and-galloway", // Dumfries and Galloway Council
		"east-hertfordshire", // East Hertfordshire District Council
		"east-lindsey", // East Lindsey District Council
		"east-lothian", // East Lothian Council
		"east-riding-of-yorkshire", // East Riding of Yorkshire Council
		"eastleigh", // Eastleigh Borough Council
		"eilean-siar", // Comhairle Nan Eilean Siar
		"enfield", // London Borough of Enfield
		"epping-forest", // Epping Forest District Council
		"exeter", // Exeter City Council
		"fife", // Fife Council
		"harborough", // Harborough District Council
		"huntingdonshire", // Huntingdonshire District Council
		"knowsley", // Knowsley Metropolitan Borough Council
		"manchester", // Manchester City Council
		"mansfield", // Mansfield
		"mid-devon", // Mid Devon District Council
		"midlothian", // Midlothian Council
		"milton-keynes", // Milton Keynes City Council
		"moray", // The Moray Council
		"new-forest", // New Forest District Council
		"newark-and-sherwood", // Newark and Sherwood District Council
		"newcastle-under-lyme", // Newcastle under Lyme
		"newcastle-upon-tyne", // Newcastle City Council
		"newham", // London Borough of Newham
		"north-east-lincolnshire", // North East Lincolnshire Council
		"north-norfolk", // North Norfolk District Council
		"north-somerset", // North Somerset Council
		"northumberland", // Northumberland County Council
		"nottingham", // Nottingham City Council
		"pembrokeshire", // Pembrokeshire County Council
		"reigate-and-banstead", // Reigate and Banstead Council
		"renfrewshire", // Renfrewshire Council
		"rhondda-cynon-taff", // Rhondda Cynon Taf County Borough Council
		"rother", // Rother District Council
		"scottish-borders", // Scottish Borders Council
		"sheffield", // Sheffield City Council
		"shropshire", // Shropshire Council
		"somerset", // Somerset Council
		"south-gloucestershire", // South Gloucestershire Council
		"south-hams", // South Hams District Council
		"south-kesteven", // South Kesteven District Council
		"south-oxfordshire", // South Oxfordshire District Council
		"south-ribble", // South Ribble Borough Council
		"southampton", // Southampton City Council
		"stockport", // Stockport Council
		"stockton-on-tees", // Stockton on Tees Borough Council
		"sunderland", // Sunderland City Council
		"teignbridge", // Teignbridge District Council
		"tendring", // Tendring District Council
		"torridge", // Torridge District Council
		"vale-of-white-horse", // Vale of White Horse District Council
		"waltham-forest", // London Borough of Waltham Forest
		"wealden", // Wealden District Council
		"west-berkshire", // West Berkshire Council
		"west-oxfordshire", // West Oxfordshire District Council
		"west-suffolk", // West Suffolk District Council
		"wigan", // Wigan Metropolitan Borough Council
		"wiltshire", // Wiltshire Council
	];

	/// <summary>
	/// The text of the notice.
	/// </summary>
	private const string _html = "<p>Collection days often change over Christmas and New Year.</p><p>If your council has announced changes, they may not be shown here yet, so check with your council before putting your bins out.</p>";

	/// <summary>
	/// The UK time zone, used to work out today's date in the UK.
	/// </summary>
	private static readonly TimeZoneInfo _ukTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

	/// <summary>
	/// Gets the festive period for a Christmas: from the Monday of the week of Christmas Day, until the Sunday of the
	/// week after the week of New Year's Day.
	/// </summary>
	/// <param name="year">The year of the Christmas.</param>
	/// <returns>The first and last dates of the festive period.</returns>
	internal static (DateOnly From, DateOnly Until) GetFestivePeriod(int year)
	{
		var christmasDay = new DateOnly(year, 12, 25);
		var newYearsDay = new DateOnly(year + 1, 1, 1);

		var from = christmasDay.AddDays(-DaysSinceMonday(christmasDay));
		var until = newYearsDay.AddDays(13 - DaysSinceMonday(newYearsDay));

		return (from, until);
	}

	/// <summary>
	/// Adds the notice to a response for an unconfirmed council, if the collector didn't return a notice of its own.
	/// </summary>
	/// <remarks>
	/// Added from the start of December, so an app that keeps the response sees it, and shown by the app from the
	/// start of the festive period. Applied to cached and fresh responses alike, and never cached itself.
	/// </remarks>
	/// <param name="response">The bin days response.</param>
	/// <param name="govUkId">The gov.uk ID of the council.</param>
	/// <param name="url">The council's website.</param>
	/// <param name="utcNow">The current time.</param>
	/// <returns>The response with the notice, or the response unchanged.</returns>
	internal static GetBinDaysResponse Add(GetBinDaysResponse response, string govUkId, Uri url, DateTimeOffset utcNow)
	{
		if (response.NextClientSideRequest != null || response.Notices != null || !_unconfirmedGovUkIds.Contains(govUkId))
		{
			return response;
		}

		var ukToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, _ukTimeZone).Date);

		// January belongs to the previous year's Christmas
		var year = ukToday.Month == 1 ? ukToday.Year - 1 : ukToday.Year;
		var (from, until) = GetFestivePeriod(year);

		if (ukToday < new DateOnly(year, 12, 1) || ukToday > until)
		{
			return response;
		}

		return new GetBinDaysResponse
		{
			NextClientSideRequest = response.NextClientSideRequest,
			BinDays = response.BinDays,
			Notices = [NoticeUtilities.CreateNotice(_html, url, until, from)!],
		};
	}

	/// <summary>
	/// Gets how many days a date is after the Monday of its week.
	/// </summary>
	private static int DaysSinceMonday(DateOnly date) => ((int)date.DayOfWeek + 6) % 7;
}
