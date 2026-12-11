namespace BinDays.Api.Services;

using BinDays.Api.Collectors.Collectors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;

/// <summary>
/// Adds a notice over Christmas and New Year to every council's bin days, according to how the council's collector
/// handles bank holiday changes.
/// </summary>
/// <remarks>
/// Many councils move collections over Christmas and New Year. BinDays shows the dates from each council's own system
/// and doesn't move them itself, as reading each council's announcements risks showing users a wrong date, so every
/// response gets a notice saying whether the council's dates include its changes. See <see cref="BankHolidayChanges"/>
/// and issue #1173.
/// </remarks>
internal static class FestiveNotice
{
	/// <summary>
	/// The notice for councils whose lookup includes their changes.
	/// </summary>
	private const string _inCouncilDataHtml = "<p>Collection days often change over Christmas and New Year.</p><p>BinDays is an independent app, not run by your council. We show the dates from your council's own system, which we believe already include its Christmas and New Year changes.</p>";

	/// <summary>
	/// The notice for councils whose changes aren't shown.
	/// </summary>
	private const string _checkWithCouncilHtml = "<p>Collection days often change over Christmas and New Year.</p><p>BinDays is an independent app, not run by your council. We show the dates from your council's own system and don't change them ourselves, so changes your council has announced elsewhere may not be shown here.</p><p>Please check with your council before putting your bins out.</p>";

	/// <summary>
	/// The UK time zone, used to work out today's date in the UK.
	/// </summary>
	private static readonly TimeZoneInfo _ukTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

	/// <summary>
	/// Gets the festive period for a Christmas: from two weeks before Christmas Day until a week after New Year's Day.
	/// </summary>
	/// <param name="year">The year of the Christmas.</param>
	/// <returns>The first and last dates of the festive period.</returns>
	internal static (DateOnly From, DateOnly Until) GetFestivePeriod(int year)
	{
		return (new DateOnly(year, 12, 25).AddDays(-14), new DateOnly(year + 1, 1, 1).AddDays(7));
	}

	/// <summary>
	/// Adds the notice for the council's collector to a response.
	/// </summary>
	/// <remarks>
	/// Added from the start of December, so an app that keeps the response sees it, and shown by the app from the
	/// start of the festive period. Added alongside any notices the collector returned, and never cached itself.
	/// <list type="bullet">
	/// <item><see cref="BankHolidayChanges.InCouncilData"/> confirmed for this Christmas: the dates include the changes.</item>
	/// <item><see cref="BankHolidayChanges.HandledByCollector"/>: nothing, as the collector has its own notice.</item>
	/// <item>Anything else: check with the council.</item>
	/// </list>
	/// </remarks>
	/// <param name="response">The bin days response.</param>
	/// <param name="collector">The council's collector.</param>
	/// <param name="utcNow">The current time.</param>
	/// <returns>The response with the notice, or the response unchanged.</returns>
	internal static GetBinDaysResponse Add(GetBinDaysResponse response, ICollector collector, DateTimeOffset utcNow)
	{
		if (response.NextClientSideRequest != null)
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

		var html = collector.BankHolidayChanges switch
		{
			BankHolidayChanges.InCouncilData when collector.BankHolidayChangesConfirmedFor == year => _inCouncilDataHtml,
			BankHolidayChanges.HandledByCollector => null,
			_ => _checkWithCouncilHtml,
		};

		if (html == null)
		{
			return response;
		}

		return new GetBinDaysResponse
		{
			NextClientSideRequest = response.NextClientSideRequest,
			BinDays = response.BinDays,
			Notices = [.. response.Notices ?? [], NoticeUtilities.CreateNotice(html, collector.WebsiteUrl, until, from)!],
		};
	}
}
