namespace BinDays.Api.Collectors.Utilities;

using BinDays.Api.Collectors.Models;
using System.Net;
using System.Text.Json;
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
	public const int MaxTextLength = 1500;

	/// <summary>
	/// The client-side request metadata key a notice is carried in between request steps.
	/// </summary>
	public const string MetadataKey = "notice";

	/// <summary>
	/// Regex for script and style elements, whose content is not text.
	/// </summary>
	[GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
	private static partial Regex NonTextElementRegex();

	/// <summary>
	/// Regex for tags that start or end a block of text, such as a paragraph or heading, which is set apart by a blank line.
	/// </summary>
	[GeneratedRegex(@"</?(p|div|h[1-6]|ul|ol|table|section|article)\b[^>]*>", RegexOptions.IgnoreCase)]
	private static partial Regex BlockTagRegex();

	/// <summary>
	/// Regex for tags that start a new line within a block, such as a line break, list item or table row.
	/// </summary>
	[GeneratedRegex(@"<br\s*/?>|</?(li|tr)\b[^>]*>", RegexOptions.IgnoreCase)]
	private static partial Regex LineBreakTagRegex();

	/// <summary>
	/// Marks where a block of text ends while the HTML is removed, so it can become a blank line.
	/// </summary>
	private const string _blockBreak = "\u0001";

	/// <summary>
	/// Regex for block breaks and the whitespace around them, so several in a row make one blank line.
	/// </summary>
	[GeneratedRegex(@"\s*\u0001[\s\u0001]*")]
	private static partial Regex BlockBreakRegex();

	/// <summary>
	/// Regex for the end of a table cell, which separates it from the next cell.
	/// </summary>
	[GeneratedRegex(@"</t[dh]>", RegexOptions.IgnoreCase)]
	private static partial Regex CellEndTagRegex();

	/// <summary>
	/// Regex for any remaining HTML tag, all of which are inline.
	/// </summary>
	[GeneratedRegex(@"<[^>]+>")]
	private static partial Regex TagRegex();

	/// <summary>
	/// Regex for runs of horizontal whitespace.
	/// </summary>
	[GeneratedRegex(@"[ \t\f\v ]+")]
	private static partial Regex HorizontalWhitespaceRegex();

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
	/// Converts HTML to plain text, with a blank line between paragraphs and headings so they are easy to tell apart, and
	/// a line break between list items, table rows and lines split by a line break.
	/// </summary>
	/// <param name="html">The HTML to convert.</param>
	/// <returns>The plain text, with no more than one blank line in a row.</returns>
	public static string ConvertHtmlToText(string html)
	{
		var text = NonTextElementRegex().Replace(html, string.Empty);
		text = BlockTagRegex().Replace(text, _blockBreak);
		text = LineBreakTagRegex().Replace(text, "\n");
		text = CellEndTagRegex().Replace(text, " ");
		text = TagRegex().Replace(text, string.Empty);
		text = WebUtility.HtmlDecode(text);

		var lines = text
			.Split('\n')
			.Select(line => HorizontalWhitespaceRegex().Replace(line, " ").Trim())
			.Where(line => line.Length > 0);

		return BlockBreakRegex().Replace(string.Join('\n', lines), "\n\n").Trim();
	}

	/// <summary>
	/// Converts a notice to a client-side request metadata value, to carry it to a later request step.
	/// </summary>
	/// <param name="notice">The notice, or null if there is none.</param>
	/// <returns>The metadata value, empty if there is no notice.</returns>
	public static string ToMetadataValue(Notice? notice) => notice == null ? string.Empty : JsonSerializer.Serialize(notice);

	/// <summary>
	/// Gets the notice carried in a client-side response's metadata under <see cref="MetadataKey"/>.
	/// </summary>
	/// <param name="clientSideResponse">The client-side response.</param>
	/// <returns>The notice, or null if none was carried.</returns>
	public static Notice? GetFromMetadata(ClientSideResponse clientSideResponse)
	{
		if (!clientSideResponse.Options.Metadata.TryGetValue(MetadataKey, out var value) || value.Length == 0)
		{
			return null;
		}

		return JsonSerializer.Deserialize<Notice>(value);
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
