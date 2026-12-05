namespace BinDays.Api.IntegrationTests.Services;

using BinDays.Api.Collectors.Models;
using BinDays.Api.Services;
using System;
using Xunit;

/// <summary>
/// Tests that <see cref="BankHolidayService"/> picks the right part of the UK for a postcode, parses the GOV.UK feed,
/// and flags only the bin days that fall on a bank holiday.
/// </summary>
public sealed class BankHolidayServiceTests
{
	/// <summary>
	/// A cut-down GOV.UK feed, where Scotland has 4 January 2027 (the 2nd January substitute) and England and Wales does not.
	/// </summary>
	private const string _bankHolidaysJson = """
		{
			"england-and-wales": {
				"division": "england-and-wales",
				"events": [
					{ "title": "Christmas Day", "date": "2026-12-25", "notes": "", "bunting": true },
					{ "title": "Boxing Day", "date": "2026-12-28", "notes": "Substitute day", "bunting": true },
					{ "title": "New Year’s Day", "date": "2027-01-01", "notes": "", "bunting": true }
				]
			},
			"scotland": {
				"division": "scotland",
				"events": [
					{ "title": "Christmas Day", "date": "2026-12-25", "notes": "", "bunting": true },
					{ "title": "New Year’s Day", "date": "2027-01-01", "notes": "", "bunting": true },
					{ "title": "2nd January", "date": "2027-01-04", "notes": "Substitute day", "bunting": true }
				]
			}
		}
		""";

	[Theory]
	[InlineData("SW1A 1AA", "england-and-wales")]
	[InlineData("CF10 1EP", "england-and-wales")] // Wales shares England's bank holidays
	[InlineData("G1 1XQ", "scotland")] // Single-letter area
	[InlineData("ga1 1aa", "england-and-wales")] // Not Glasgow, despite starting with G
	[InlineData("eh1 1yz", "scotland")]
	[InlineData(" KA18 1AA ", "scotland")]
	[InlineData("BT1 5GS", "northern-ireland")]
	public void GetDivision_ReturnsDivisionForPostcodeArea(string postcode, string expectedDivision)
	{
		Assert.Equal(expectedDivision, BankHolidayService.GetDivision(postcode));
	}

	[Theory]
	[InlineData("2026-12-25", "SW1A 1AA", "Christmas Day")]
	[InlineData("2026-12-26", "SW1A 1AA", "Boxing Day")]
	[InlineData("2027-01-01", "BT1 5GS", "New Year's Day")]
	[InlineData("2027-01-02", "EH1 1YZ", "2nd January")]
	[InlineData("2027-01-02", "SW1A 1AA", null)] // Only a holiday in Scotland
	[InlineData("2026-12-28", "SW1A 1AA", null)] // Substitute bank holiday, when most councils collect as normal
	[InlineData("2026-12-24", "SW1A 1AA", null)]
	public void GetHoliday_ReturnsHolidayForDateAndPostcode(string date, string postcode, string? expectedHoliday)
	{
		Assert.Equal(expectedHoliday, BankHolidayService.GetHoliday(DateOnly.Parse(date), postcode));
	}

	[Fact]
	public void ParseBankHolidays_ReturnsTitlesByDivisionAndDate()
	{
		var bankHolidays = BankHolidayService.ParseBankHolidays(_bankHolidaysJson);

		Assert.Equal(2, bankHolidays.Count);
		Assert.Equal("Boxing Day", bankHolidays["england-and-wales"][new DateOnly(2026, 12, 28)]);
		Assert.Equal("2nd January", bankHolidays["scotland"][new DateOnly(2027, 1, 4)]);
		Assert.False(bankHolidays["scotland"].ContainsKey(new DateOnly(2026, 12, 28)));
	}

	[Fact]
	public void FindConflicts_ReturnsOnlyBinDaysOnBankHolidays_InDateOrder()
	{
		var bankHolidays = BankHolidayService.ParseBankHolidays(_bankHolidaysJson)["england-and-wales"];
		var address = new Address { Postcode = "SW1A 1AA", Uid = "1" };

		BinDay[] binDays =
		[
			new() { Date = new DateOnly(2027, 1, 1), Address = address, Bins = [] },
			new() { Date = new DateOnly(2026, 12, 24), Address = address, Bins = [] },
			new() { Date = new DateOnly(2026, 12, 25), Address = address, Bins = [] },
		];

		var conflicts = BankHolidayService.FindConflicts(binDays, bankHolidays);

		Assert.Collection(
			conflicts,
			conflict =>
			{
				Assert.Equal(new DateOnly(2026, 12, 25), conflict.BinDay.Date);
				Assert.Equal("Christmas Day", conflict.BankHoliday);
			},
			conflict =>
			{
				Assert.Equal(new DateOnly(2027, 1, 1), conflict.BinDay.Date);
				Assert.Equal("New Year’s Day", conflict.BankHoliday);
			});
	}

	[Fact]
	public void FindConflicts_ReturnsNothing_WhenNoBinDayIsOnABankHoliday()
	{
		var bankHolidays = BankHolidayService.ParseBankHolidays(_bankHolidaysJson)["scotland"];
		var address = new Address { Postcode = "EH1 1YZ", Uid = "1" };

		BinDay[] binDays =
		[
			new() { Date = new DateOnly(2026, 12, 28), Address = address, Bins = [] },
		];

		Assert.Empty(BankHolidayService.FindConflicts(binDays, bankHolidays));
	}
}
