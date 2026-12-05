namespace BinDays.Api.IntegrationTests.Utilities;

using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Linq;
using Xunit;

public class ProcessingUtilitiesTests
{
	[Theory]
	[InlineData("SW1A 0AA", "SW1A 0AA")]
	[InlineData("SW1A0AA", "SW1A 0AA")]
	[InlineData("sw1a 0aa", "SW1A 0AA")]
	[InlineData("SW1A  0AA", "SW1A 0AA")]
	[InlineData(" SW1A 0AA ", "SW1A 0AA")]
	[InlineData("SW1A\t0AA", "SW1A 0AA")] // Tab
	[InlineData("SW1A\u00A00AA", "SW1A 0AA")] // Non-breaking space
	public void FormatPostcode_CleansSpacesCorrectly(string input, string expected)
	{
		var result = ProcessingUtilities.FormatPostcode(input);
		Assert.Equal(expected, result);
	}

	[Theory]
	[InlineData(
		"dxp-sessionid=abc123; Max-Age=3600; Secure; HttpOnly; Path=/, __cf_bm=def456; HttpOnly; SameSite=None; Secure; Path=/; Domain=www.enfield.gov.uk; Expires=Sat, 22 Aug 2026 10:17:38 GMT",
		"dxp-sessionid=abc123; __cf_bm=def456")]
	[InlineData(
		"dxp-sessionid=abc123; Max-Age=3600; Secure; HttpOnly; Path=/\n__cf_bm=def456; HttpOnly; SameSite=None; Secure; Path=/; Domain=www.enfield.gov.uk; Expires=Sat, 22 Aug 2026 10:17:38 GMT",
		"dxp-sessionid=abc123; __cf_bm=def456")]
	public void ParseSetCookieHeaderForRequestCookie_ParsesMultipleCookies(string setCookieHeader, string expected)
	{
		var result = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader);

		Assert.Equal(expected, result);
	}

	[Fact]
	public void ProcessBinDays_WithDateChanges_MovesEachMatchingBinBeforeDroppingPastDates()
	{
		var today = DateOnly.FromDateTime(DateTime.Now);
		var address = new Address { Postcode = "AB1 2CD", Uid = "1" };
		var generalWaste = new Bin { Name = "General Waste", Colour = BinColour.Black, Keys = ["General"] };
		var recycling = new Bin { Name = "Recycling", Colour = BinColour.Blue, Keys = ["Recycling"] };
		var glass = new Bin { Name = "Glass", Colour = BinColour.Purple, Keys = ["Glass"] };
		var gardenWaste = new Bin { Name = "Garden Waste", Colour = BinColour.Brown, Keys = ["Garden"] };

		BinDay[] binDays =
		[
			new() { Date = today.AddDays(-1), Address = address, Bins = [generalWaste, recycling] },
			new() { Date = today.AddDays(7), Address = address, Bins = [generalWaste, recycling, glass] },
			new() { Date = today.AddDays(8), Address = address, Bins = [gardenWaste] },
		];

		DateChange[] dateChanges =
		[
			new() { From = today.AddDays(-1), To = today.AddDays(1), Bins = ["General Waste"] },
			new() { From = today.AddDays(7), To = today.AddDays(8), Bins = ["General Waste"] },
			new() { From = today.AddDays(7), To = today.AddDays(9), Bins = ["Recycling"] },
		];

		var result = ProcessingUtilities.ProcessBinDays(binDays, dateChanges);

		// Yesterday's general waste moved to tomorrow is kept while yesterday's recycling is dropped, and glass, with no
		// change, stays put while the general waste collected with it joins the garden waste the day after
		Assert.Equal([today.AddDays(1), today.AddDays(7), today.AddDays(8), today.AddDays(9)], result.Select(binDay => binDay.Date));
		Assert.Equal([generalWaste], result.ElementAt(0).Bins);
		Assert.Equal([glass], result.ElementAt(1).Bins);
		Assert.Equal(["Garden Waste", "General Waste"], result.ElementAt(2).Bins.Select(bin => bin.Name).Order());
		Assert.Equal([recycling], result.ElementAt(3).Bins);
	}
}
