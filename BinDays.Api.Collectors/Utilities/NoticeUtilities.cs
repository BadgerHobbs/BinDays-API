namespace BinDays.Api.Collectors.Utilities;

using BinDays.Api.Collectors.Models;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Provides utility methods for creating notices from the text councils publish on their websites.
/// </summary>
/// <remarks>
/// A notice is optional: a collector that can't find one returns its bin days without it, rather than failing the
/// lookup. Methods here return null instead of throwing when the text is missing or unusable.
/// </remarks>
public static partial class NoticeUtilities
{
	/// <summary>
	/// The maximum length of a notice's text, so it fits in a banner.
	/// </summary>
	public const int MaxTextLength = 500;

	/// <summary>
	/// Regex for script and style elements, whose content is not text.
	/// </summary>
	[GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
	private static partial Regex NonTextElementRegex();

	/// <summary>
	/// Regex for tags that end a line of text.
	/// </summary>
	[GeneratedRegex(@"<br\s*/?>|</(p|div|li|h[1-6]|tr|ul|ol|table|section|article)>", RegexOptions.IgnoreCase)]
	private static partial Regex LineBreakTagRegex();

	/// <summary>
	/// Regex for any remaining HTML tag.
	/// </summary>
	[GeneratedRegex(@"<[^>]+>")]
	private static partial Regex TagRegex();

	/// <summary>
	/// Regex for runs of horizontal whitespace.
	/// </summary>
	[GeneratedRegex(@"[ \t\f\v ]+")]
	private static partial Regex HorizontalWhitespaceRegex();

	/// <summary>
	/// Regex for dates with a year, e.g. "Friday 25th December 2026" or "1 January 2027".
	/// </summary>
	[GeneratedRegex(@"\b(?<day>\d{1,2})(?:st|nd|rd|th)?\s+(?<month>January|February|March|April|May|June|July|August|September|October|November|December)\s+(?<year>20\d{2})\b", RegexOptions.IgnoreCase)]
	private static partial Regex DateWithYearRegex();

	/// <summary>
	/// Regex for the year of a Christmas period, e.g. "Christmas 2026", "2026/27" or "2026 to 2027".
	/// </summary>
	[GeneratedRegex(@"\bChristmas(?:\s+and\s+New\s+Year)?\s+(?<year>20\d{2})\b|\b(?<year>20\d{2})\s*(?:/|-|–|to)\s*(?:20)?\d{2}\b", RegexOptions.IgnoreCase)]
	private static partial Regex ChristmasYearRegex();

	/// <summary>
	/// Creates a notice from the HTML or text a council publishes.
	/// </summary>
	/// <param name="html">The notice's HTML or text.</param>
	/// <param name="url">The council page the notice was taken from.</param>
	/// <param name="until">The last date the notice applies to.</param>
	/// <param name="from">The first date the notice affects, if the council states one.</param>
	/// <returns>The notice, or null if no text remains once the HTML is removed.</returns>
	public static Notice? CreateNotice(string html, Uri url, DateOnly until, DateOnly? from = null)
	{
		var text = ConvertHtmlToText(html);

		if (text.Length == 0)
		{
			return null;
		}

		return new Notice
		{
			Text = Truncate(text),
			Url = url,
			From = from,
			Until = until,
		};
	}

	/// <summary>
	/// Converts HTML to plain text, keeping a line break where a paragraph, heading or list item ends.
	/// </summary>
	/// <param name="html">The HTML to convert.</param>
	/// <returns>The plain text, with blank lines removed.</returns>
	public static string ConvertHtmlToText(string html)
	{
		var text = NonTextElementRegex().Replace(html, string.Empty);
		text = LineBreakTagRegex().Replace(text, "\n");
		text = TagRegex().Replace(text, " ");
		text = WebUtility.HtmlDecode(text);

		var lines = text
			.Split('\n')
			.Select(line => HorizontalWhitespaceRegex().Replace(line, " ").Trim())
			.Where(line => line.Length > 0);

		return string.Join('\n', lines);
	}

	/// <summary>
	/// Finds every date in the text that states its year.
	/// </summary>
	/// <remarks>
	/// Dates without a year are ignored rather than given one, so a notice is never dated by guessing.
	/// </remarks>
	/// <param name="text">The text to search.</param>
	/// <returns>The dates found, in the order they appear.</returns>
	public static IReadOnlyCollection<DateOnly> FindDates(string text)
	{
		var dates = new List<DateOnly>();

		foreach (Match match in DateWithYearRegex().Matches(text))
		{
			var value = $"{match.Groups["day"].Value} {match.Groups["month"].Value} {match.Groups["year"].Value}";

			if (DateOnly.TryParseExact(value, "d MMMM yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
			{
				dates.Add(date);
			}
		}

		return [.. dates];
	}

	/// <summary>
	/// Gets the last date a Christmas and New Year notice applies to.
	/// </summary>
	/// <remarks>
	/// The year comes from the notice itself: a heading such as "Christmas 2026" or "2026/27", or a December or
	/// January date that states its year. The notice then applies until 31 January, or until the last date it
	/// states if that is later. Without a year the notice could be last year's, so null is returned.
	/// </remarks>
	/// <param name="text">The notice text.</param>
	/// <returns>The last date the notice applies to, or null if the notice doesn't say which Christmas it is for.</returns>
	public static DateOnly? GetChristmasNoticeUntil(string text)
	{
		var dates = FindDates(text);

		int? christmasYear = null;

		var yearMatch = ChristmasYearRegex().Match(text);
		if (yearMatch.Success)
		{
			christmasYear = int.Parse(yearMatch.Groups["year"].Value, CultureInfo.InvariantCulture);
		}
		else
		{
			var festiveDate = dates.FirstOrDefault(date => date.Month is 12 or 1);

			if (festiveDate != default)
			{
				christmasYear = festiveDate.Month == 12 ? festiveDate.Year : festiveDate.Year - 1;
			}
		}

		if (christmasYear == null)
		{
			return null;
		}

		var until = new DateOnly(christmasYear.Value + 1, 1, 31);

		if (dates.Count > 0 && dates.Max() > until)
		{
			until = dates.Max();
		}

		return until;
	}

	/// <summary>
	/// Shortens text to <see cref="MaxTextLength"/>, ending at a sentence or word where possible.
	/// </summary>
	/// <param name="text">The text to shorten.</param>
	/// <returns>The text, shortened with an ellipsis if it was too long.</returns>
	private static string Truncate(string text)
	{
		if (text.Length <= MaxTextLength)
		{
			return text;
		}

		var cut = text[..MaxTextLength];

		var sentenceEnd = cut.LastIndexOfAny(['.', '!', '?']);
		if (sentenceEnd >= MaxTextLength / 2)
		{
			return cut[..(sentenceEnd + 1)];
		}

		var wordEnd = cut.LastIndexOfAny([' ', '\n']);
		if (wordEnd > 0)
		{
			cut = cut[..wordEnd];
		}

		return $"{cut.TrimEnd()}…";
	}
}
