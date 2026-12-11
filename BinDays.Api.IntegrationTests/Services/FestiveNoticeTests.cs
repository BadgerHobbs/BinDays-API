namespace BinDays.Api.IntegrationTests.Services;

using BinDays.Api.Collectors.Models;
using BinDays.Api.Services;
using System;
using Xunit;

/// <summary>
/// Tests that <see cref="FestiveNotice"/> adds its notice only for unconfirmed councils, only over the festive period,
/// and never over a council's own notice.
/// </summary>
public sealed class FestiveNoticeTests
{
	private static readonly Uri _url = new("https://www.example.gov.uk/");

	[Theory]
	[InlineData(2026, "2026-12-21", "2027-01-10")]
	[InlineData(2027, "2027-12-20", "2028-01-09")]
	[InlineData(2028, "2028-12-25", "2029-01-14")]
	public void GetFestivePeriod_RunsFromChristmasWeekToTheWeekAfterNewYear(int year, string from, string until)
	{
		var (From, Until) = FestiveNotice.GetFestivePeriod(year);

		Assert.Equal(DateOnly.Parse(from), From);
		Assert.Equal(DateOnly.Parse(until), Until);
	}

	[Theory]
	[InlineData("2026-11-30T12:00:00Z", false)]
	[InlineData("2026-12-11T12:00:00Z", true)]
	[InlineData("2027-01-10T12:00:00Z", true)]
	[InlineData("2027-01-11T12:00:00Z", false)]
	public void Add_AddsTheNoticeFromDecemberUntilTheEndOfTheFestivePeriod(string utcNow, bool expectNotice)
	{
		var result = FestiveNotice.Add(CreateResponse(), "wiltshire", _url, DateTimeOffset.Parse(utcNow));

		Assert.Equal(expectNotice, result.Notices != null);
	}

	[Fact]
	public void Add_SetsTheFestivePeriodAndCouncilWebsite()
	{
		var notice = Assert.Single(FestiveNotice.Add(CreateResponse(), "wiltshire", _url, DateTimeOffset.Parse("2026-12-11T12:00:00Z")).Notices!);

		Assert.Equal(new DateOnly(2026, 12, 21), notice.From);
		Assert.Equal(new DateOnly(2027, 1, 10), notice.Until);
		Assert.Equal(_url, notice.Url);
	}

	[Fact]
	public void Add_LeavesConfirmedCouncilsUnchanged()
	{
		var response = CreateResponse();

		Assert.Same(response, FestiveNotice.Add(response, "hart", _url, DateTimeOffset.Parse("2026-12-21T12:00:00Z")));
	}

	[Fact]
	public void Add_LeavesTheCouncilsOwnNoticeUnchanged()
	{
		var response = new GetBinDaysResponse
		{
			BinDays = [],
			Notices = [new Notice { Text = "Council notice", Url = _url, Until = new DateOnly(2027, 1, 10) }],
		};

		Assert.Same(response, FestiveNotice.Add(response, "wiltshire", _url, DateTimeOffset.Parse("2026-12-21T12:00:00Z")));
	}

	private static GetBinDaysResponse CreateResponse() => new() { BinDays = [] };
}
