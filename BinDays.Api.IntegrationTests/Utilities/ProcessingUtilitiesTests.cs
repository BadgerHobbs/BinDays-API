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
	public void ApplyDateChanges_MovesEachMatchingBinAndMergesInDateOrder()
	{
		var address = new Address { Postcode = "AB1 2CD", Uid = "1" };
		var generalWaste = new Bin { Name = "General Waste", Colour = BinColour.Black, Keys = ["General"] };
		var recycling = new Bin { Name = "Recycling", Colour = BinColour.Blue, Keys = ["Recycling"] };
		var glass = new Bin { Name = "Glass", Colour = BinColour.Purple, Keys = ["Glass"] };
		var gardenWaste = new Bin { Name = "Garden Waste", Colour = BinColour.Brown, Keys = ["Garden"] };

		BinDay[] binDays =
		[
			new() { Date = new(2027, 1, 1), Address = address, Bins = [ generalWaste ] },
			new() { Date = new(2026, 12, 25), Address = address, Bins = [ generalWaste, recycling, glass ] },
			new() { Date = new(2026, 12, 26), Address = address, Bins = [ gardenWaste ] },
		];

		DateChange[] dateChanges =
		[
			new() { From = new(2026, 12, 25), To = new(2026, 12, 26), Bins = [ "General Waste" ] },
			new() { From = new(2026, 12, 25), To = new(2026, 12, 27), Bins = [ "Recycling" ] },
			new() { From = new(2027, 1, 1), To = new(2027, 1, 2) },
		];

		var result = ProcessingUtilities.ApplyDateChanges(binDays, dateChanges);

		// Glass has no change, so stays on Christmas Day, while general waste joins the garden waste on Boxing Day
		Assert.Equal(
			[new(2026, 12, 25), new(2026, 12, 26), new(2026, 12, 27), new(2027, 1, 2)],
			result.Select(binDay => binDay.Date)
		);
		Assert.Equal([glass], result.ElementAt(0).Bins);
		Assert.Equal([generalWaste, gardenWaste], result.ElementAt(1).Bins);
		Assert.Equal([recycling], result.ElementAt(2).Bins);
		Assert.Equal([generalWaste], result.ElementAt(3).Bins);
	}
}
