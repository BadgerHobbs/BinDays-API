namespace BinDays.Api.Services;

using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;

/// <summary>
/// Adds a temporary notice over Christmas and New Year to every council's bin days, unless the council has a notice of
/// its own.
/// </summary>
/// <remarks>
/// Many councils move collections over Christmas and New Year, and not every council's lookup or collector shows the
/// changes, so every response gets a reminder to check with the council. A collector that returns its own notice (for
/// example one describing the council's changes) keeps it instead. See issue #1173.
/// </remarks>
internal static class FestiveNotice
{
	/// <summary>
	/// The text of the notice.
	/// </summary>
	private const string _html = "<p>Collection days often change over Christmas and New Year.</p><p>If your council has announced changes, they may not be shown here yet, so check with your council before putting your bins out.</p>";

	/// <summary>
	/// The UK time zone, used to work out today's date in the UK.
	/// </summary>
	private static readonly TimeZoneInfo _ukTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

	/// <summary>
	/// Gets the festive period for a Christmas: from a week before Christmas Day until a week after New Year's Day.
	/// </summary>
	/// <param name="year">The year of the Christmas.</param>
	/// <returns>The first and last dates of the festive period.</returns>
	internal static (DateOnly From, DateOnly Until) GetFestivePeriod(int year)
	{
		return (new DateOnly(year, 12, 25).AddDays(-7), new DateOnly(year + 1, 1, 1).AddDays(7));
	}

	/// <summary>
	/// Adds the notice to a response, if the collector didn't return a notice of its own.
	/// </summary>
	/// <remarks>
	/// Added from the start of December, so an app that keeps the response sees it, and shown by the app from the
	/// start of the festive period. Applied to cached and fresh responses alike, and never cached itself.
	/// </remarks>
	/// <param name="response">The bin days response.</param>
	/// <param name="url">The council's website.</param>
	/// <param name="utcNow">The current time.</param>
	/// <returns>The response with the notice, or the response unchanged.</returns>
	internal static GetBinDaysResponse Add(GetBinDaysResponse response, Uri url, DateTimeOffset utcNow)
	{
		if (response.NextClientSideRequest != null || response.Notices != null)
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
}
