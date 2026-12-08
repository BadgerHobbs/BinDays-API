namespace BinDays.Api.IntegrationTests.Utilities;

using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using Xunit;

public class NoticeUtilitiesTests
{
	private static readonly Uri _url = new("https://www.example.gov.uk/christmas");

	[Fact]
	public void ConvertHtmlToText_KeepsLinesAndRemovesMarkup()
	{
		const string html = """
			<div class="notice"><h2>Christmas&nbsp;2026</h2>
			<script>var x = 1;</script>
			<p>Collections move <strong>one day later</strong> from 25 December.<br>Please put bins out by 7am.</p>
			<ul><li>Friday 25th December 2026 &ndash; Saturday 26th December 2026</li></ul></div>
			""";

		var text = NoticeUtilities.ConvertHtmlToText(html);

		Assert.Equal(
			"Christmas 2026\n\nCollections move one day later from 25 December.\nPlease put bins out by 7am.\n\nFriday 25th December 2026 – Saturday 26th December 2026",
			text);
	}

	[Fact]
	public void ConvertHtmlToText_KeepsTableRowsOnSingleLines()
	{
		const string html = """
			<p>Revised collection days:</p>
			<table><tr><td>Friday 25 December</td><td>Saturday 26 December</td></tr>
			<tr><td>Friday 1 January</td><td>Saturday 2 January</td></tr></table>
			""";

		var text = NoticeUtilities.ConvertHtmlToText(html);

		Assert.Equal(
			"Revised collection days:\n\nFriday 25 December Saturday 26 December\nFriday 1 January Saturday 2 January",
			text);
	}

	[Fact]
	public void CreateNotice_ReturnsNullWhenNoTextRemains()
	{
		var notice = NoticeUtilities.CreateNotice("<div> <br/> </div>", _url, new DateOnly(2027, 1, 31));

		Assert.Null(notice);
	}

	[Fact]
	public void CreateNotice_ShortensLongTextAtASentence()
	{
		var sentence = "Collections over Christmas will be one day later than usual. ";
		var html = string.Concat(Enumerable.Repeat(sentence, 40));

		var notice = NoticeUtilities.CreateNotice(html, _url, new DateOnly(2027, 1, 31))!;

		Assert.True(notice.Text.Length <= NoticeUtilities.MaxTextLength);
		Assert.True(notice.Text.Length > NoticeUtilities.MaxTextLength / 2);
		Assert.EndsWith("usual.", notice.Text);
	}

	[Fact]
	public void GetFromMetadata_ReturnsTheNoticeCarriedFromAnEarlierStep()
	{
		var notice = NoticeUtilities.CreateNotice("Christmas 2026 changes", _url, new DateOnly(2027, 1, 31), new DateOnly(2026, 12, 25))!;

		var clientSideResponse = new ClientSideResponse
		{
			RequestId = 2,
			StatusCode = 200,
			Headers = [],
			Content = string.Empty,
			ReasonPhrase = "OK",
			Options = new ClientSideOptions
			{
				Metadata =
				{
					{ NoticeUtilities.MetadataKey, NoticeUtilities.ToMetadataValue(notice) },
				},
			},
		};

		var carried = NoticeUtilities.GetFromMetadata(clientSideResponse)!;

		Assert.Equal(notice.Text, carried.Text);
		Assert.Equal(notice.Url, carried.Url);
		Assert.Equal(notice.From, carried.From);
		Assert.Equal(notice.Until, carried.Until);
	}

	[Fact]
	public void GetFromMetadata_ReturnsNullWhenNoNoticeWasCarried()
	{
		var clientSideResponse = new ClientSideResponse
		{
			RequestId = 2,
			StatusCode = 200,
			Headers = [],
			Content = string.Empty,
			ReasonPhrase = "OK",
			Options = new ClientSideOptions
			{
				Metadata =
				{
					{ NoticeUtilities.MetadataKey, NoticeUtilities.ToMetadataValue(null) },
				},
			},
		};

		Assert.Null(NoticeUtilities.GetFromMetadata(clientSideResponse));
	}

	[Theory]
	[InlineData("Christmas 2026 bin collections", "2027-01-31")]
	[InlineData("Christmas and New Year 2026 collection changes", "2027-01-31")]
	[InlineData("Festive collections 2026/27", "2027-01-31")]
	[InlineData("Festive collections 2026 to 2027", "2027-01-31")]
	[InlineData("Friday 25th December 2026 moves to Saturday 26th December 2026", "2026-12-26")]
	[InlineData("Friday 1 January 2027 moves to Saturday 2 January 2027", "2027-01-02")]
	[InlineData("Christmas 2026: no garden waste from Friday 25th December 2026, resuming Saturday 9th January 2027", "2027-01-09")]
	[InlineData("Christmas 2026: the last changed collection is Monday 8 February 2027", "2027-02-08")]
	public void GetChristmasNoticeUntil_UsesTheYearInTheNotice(string text, string expected)
	{
		var until = NoticeUtilities.GetChristmasNoticeUntil(text);

		Assert.Equal(DateOnly.Parse(expected), until);
	}

	[Theory]
	[InlineData("Collections will change over Christmas and New Year.")]
	[InlineData("Friday 25 December moves to Saturday 26 December.")]
	public void GetChristmasNoticeUntil_ReturnsNullWithoutAYear(string text)
	{
		Assert.Null(NoticeUtilities.GetChristmasNoticeUntil(text));
	}

	[Fact]
	public void FindDates_IgnoresDatesWithoutAYear()
	{
		var dates = NoticeUtilities.FindDates("Friday 25 December, then Saturday 2nd January 2027.");

		Assert.Equal([new DateOnly(2027, 1, 2)], dates);
	}
}
