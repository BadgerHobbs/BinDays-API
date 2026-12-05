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
	public void RescheduleBinDays_MovesEachBinAndMergesInDateOrder()
	{
		var address = new Address();
		var generalWaste = new Bin { Name = "General Waste", Colour = BinColour.Green, Keys = ["General"] };
		var recycling = new Bin { Name = "Recycling", Colour = BinColour.Blue, Keys = ["Recycling"] };
		var foodWaste = new Bin { Name = "Food Waste", Colour = BinColour.Brown, Keys = ["Food"] };

		BinDay[] binDays =
		[
			new() { Date = new(2099, 12, 25), Address = address, Bins = [ generalWaste, recycling ] },
			new() { Date = new(2099, 12, 26), Address = address, Bins = [ foodWaste ] },
		];

		// General waste moves forward onto the food waste day, recycling moves back a day.
		var result = ProcessingUtilities.RescheduleBinDays(binDays, (date, bin) => bin.Name switch
		{
			"General Waste" => date.AddDays(1),
			"Recycling" => date.AddDays(-1),
			_ => date,
		});

		Assert.Collection(
			result,
			binDay =>
			{
				Assert.Equal(new DateOnly(2099, 12, 24), binDay.Date);
				Assert.Equal(["Recycling"], binDay.Bins.Select(bin => bin.Name));
			},
			binDay =>
			{
				Assert.Equal(new DateOnly(2099, 12, 26), binDay.Date);
				Assert.Equal(["General Waste", "Food Waste"], binDay.Bins.Select(bin => bin.Name));
			}
		);
	}
}
