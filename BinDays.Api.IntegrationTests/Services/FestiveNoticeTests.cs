namespace BinDays.Api.IntegrationTests.Services;

using BinDays.Api.Collectors.Collectors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Services;
using System;
using Xunit;

/// <summary>
/// Tests that <see cref="FestiveNotice"/> adds the notice for each kind of <see cref="BankHolidayChanges"/>, only over
/// the festive period.
/// </summary>
public sealed class FestiveNoticeTests
{
	private const string _checkWithCouncil = "check with your council";

	private const string _alreadyIncluded = "already include these changes";

	private static readonly DateTimeOffset _christmasWeek = DateTimeOffset.Parse("2026-12-21T12:00:00Z");

	private static readonly Notice _ownNotice = new() { Text = "Council notice", Url = new("https://www.example.gov.uk/notice"), Until = new DateOnly(2027, 1, 8) };

	[Theory]
	[InlineData(2026, "2026-12-18", "2027-01-08")]
	[InlineData(2027, "2027-12-18", "2028-01-08")]
	public void GetFestivePeriod_RunsFromAWeekBeforeChristmasToAWeekAfterNewYear(int year, string from, string until)
	{
		var (From, Until) = FestiveNotice.GetFestivePeriod(year);

		Assert.Equal(DateOnly.Parse(from), From);
		Assert.Equal(DateOnly.Parse(until), Until);
	}

	[Theory]
	[InlineData("2026-11-30T12:00:00Z", false)]
	[InlineData("2026-12-11T12:00:00Z", true)]
	[InlineData("2027-01-08T12:00:00Z", true)]
	[InlineData("2027-01-09T12:00:00Z", false)]
	public void Add_AddsTheNoticeFromDecemberUntilTheEndOfTheFestivePeriod(string utcNow, bool expectNotice)
	{
		var result = FestiveNotice.Add(CreateResponse(), new FakeCollector(BankHolidayChanges.Unknown), DateTimeOffset.Parse(utcNow));

		Assert.Equal(expectNotice, result.Notices != null);
	}

	[Fact]
	public void Add_SetsTheFestivePeriodAndCouncilWebsite()
	{
		var collector = new FakeCollector(BankHolidayChanges.Unknown);

		var notice = Assert.Single(FestiveNotice.Add(CreateResponse(), collector, _christmasWeek).Notices!);

		Assert.Equal(new DateOnly(2026, 12, 18), notice.From);
		Assert.Equal(new DateOnly(2027, 1, 8), notice.Until);
		Assert.Equal(FakeCollector.WebsiteUrl, notice.Url);
	}

	[Fact]
	public void Add_RemindsUnknownCouncilsToCheckAlongsideTheirOwnNotices()
	{
		var result = FestiveNotice.Add(CreateResponse(_ownNotice), new FakeCollector(BankHolidayChanges.Unknown), _christmasWeek);

		Assert.Equal(2, result.Notices!.Count);
		Assert.Contains(_checkWithCouncil, result.Notices.Last().Text);
	}

	[Fact]
	public void Add_SaysTheDatesIncludeTheChangesWhenConfirmedForThisChristmas()
	{
		var result = FestiveNotice.Add(CreateResponse(), new FakeCollector(BankHolidayChanges.InCouncilData, 2026), _christmasWeek);

		Assert.Contains(_alreadyIncluded, Assert.Single(result.Notices!).Text);
	}

	[Fact]
	public void Add_RemindsCouncilsConfirmedForAnotherChristmasToCheck()
	{
		var result = FestiveNotice.Add(CreateResponse(), new FakeCollector(BankHolidayChanges.InCouncilData, 2025), _christmasWeek);

		Assert.Contains(_checkWithCouncil, Assert.Single(result.Notices!).Text);
	}

	[Fact]
	public void Add_LeavesTheCollectorsOwnNoticeAlone()
	{
		var response = CreateResponse(_ownNotice);

		Assert.Same(response, FestiveNotice.Add(response, new FakeCollector(BankHolidayChanges.HandledByCollector), _christmasWeek));
	}

	[Fact]
	public void Add_RemindsCouncilsToCheckWhenTheCollectorReturnsNoNotice()
	{
		var result = FestiveNotice.Add(CreateResponse(), new FakeCollector(BankHolidayChanges.HandledByCollector), _christmasWeek);

		Assert.Contains(_checkWithCouncil, Assert.Single(result.Notices!).Text);
	}

	private static GetBinDaysResponse CreateResponse(params Notice[] notices) => new()
	{
		BinDays = [],
		Notices = notices.Length > 0 ? notices : null,
	};

	/// <summary>
	/// A collector with a given <see cref="BankHolidayChanges"/>, which is all the notice reads.
	/// </summary>
	private sealed class FakeCollector(BankHolidayChanges bankHolidayChanges, int? confirmedFor = null) : ICollector
	{
		public static string Name => "Fake Collector";

		public static Uri WebsiteUrl => new("https://www.example.gov.uk/");

		public static string GovUkId => "fake-collector";

		public static Uri GovUkUrl => new("https://www.gov.uk/find-out-when-your-bin-collection-day-is/fake-collector");

		public static int Version => 1;

		public BankHolidayChanges BankHolidayChanges => bankHolidayChanges;

		public int? BankHolidayChangesConfirmedFor => confirmedFor;

		public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse) => throw new NotImplementedException();

		public GetBinDaysResponse GetBinDays(Address address, ClientSideResponse? clientSideResponse) => throw new NotImplementedException();
	}
}
