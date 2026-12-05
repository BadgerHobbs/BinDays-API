namespace BinDays.Api.IntegrationTests.Controllers;

using BinDays.Api.Collectors.Models;
using BinDays.Api.Controllers;
using System;
using System.Linq;
using Xunit;

/// <summary>
/// Tests that <see cref="CollectorsController.MarkHolidays"/> marks only the bin days that fall on a holiday.
/// </summary>
public sealed class CollectorsControllerHolidayTests
{
	[Fact]
	public void MarkHolidays_MarksOnlyBinDaysOnAHoliday()
	{
		var address = new Address { Postcode = "PH1 1AA", Uid = "1" };
		var bin = new Bin { Name = "General Waste", Colour = BinColour.Green, Keys = ["General"] };

		var response = new GetBinDaysResponse
		{
			BinDays =
			[
				new() { Date = new DateOnly(2026, 12, 24), Address = address, Bins = [bin] },
				new() { Date = new DateOnly(2026, 12, 25), Address = address, Bins = [bin] },
				new() { Date = new DateOnly(2027, 1, 2), Address = address, Bins = [bin] },
			],
		};

		var result = CollectorsController.MarkHolidays(response, address.Postcode);

		Assert.Equal([null, "Christmas Day", "2nd January"], result.BinDays!.Select(binDay => binDay.Holiday));
		Assert.Equal([bin], result.BinDays!.ElementAt(1).Bins);
	}
}
