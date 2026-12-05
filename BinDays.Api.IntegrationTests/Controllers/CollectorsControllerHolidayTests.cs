namespace BinDays.Api.IntegrationTests.Controllers;

using BinDays.Api.Collectors.Models;
using BinDays.Api.Controllers;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

/// <summary>
/// Tests that <see cref="CollectorsController.MarkHolidays"/> marks only the bin days that fall on a bank holiday.
/// </summary>
public sealed class CollectorsControllerHolidayTests
{
	[Fact]
	public void MarkHolidays_MarksOnlyBinDaysOnABankHoliday()
	{
		var address = new Address { Postcode = "SW1A 1AA", Uid = "1" };
		var bin = new Bin { Name = "General Waste", Colour = BinColour.Green, Keys = ["General"] };

		var bankHolidays = new Dictionary<DateOnly, string>
		{
			[new DateOnly(2026, 12, 25)] = "Christmas Day",
			[new DateOnly(2026, 12, 28)] = "Boxing Day",
		};

		var response = new GetBinDaysResponse
		{
			BinDays =
			[
				new() { Date = new DateOnly(2026, 12, 24), Address = address, Bins = [bin] },
				new() { Date = new DateOnly(2026, 12, 25), Address = address, Bins = [bin] },
				new() { Date = new DateOnly(2026, 12, 28), Address = address, Bins = [bin] },
			],
		};

		var result = CollectorsController.MarkHolidays(response, bankHolidays);

		Assert.Equal([null, "Christmas Day", "Boxing Day"], result.BinDays!.Select(binDay => binDay.Holiday));
		Assert.Equal([bin], result.BinDays!.ElementAt(1).Bins);
	}
}
