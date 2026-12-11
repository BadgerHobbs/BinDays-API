namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for West Devon Borough Council.
/// </summary>
internal sealed partial class WestDevonBoroughCouncil : FccCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "West Devon Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://westdevon.fccenvironment.co.uk/mycollections");

	/// <inheritdoc/>
	public override string GovUkId => "west-devon";

	/// <inheritdoc/>
	protected override string BaseUrl => "https://westdevon.fccenvironment.co.uk/";

	/// <inheritdoc/>
	protected override string CollectionDetailsEndpoint => "ajaxprocessor/getcollectiondetails";

	/// <inheritdoc/>
	protected override string? ChristmasChangesUrl => "https://www.westdevon.gov.uk/waste-and-recycling/guide-waste-and-recycling/christmas-collection-dates";

	/// <summary>
	/// Regex for the usual and new collection days of each row in the table of Christmas changes, e.g. "Friday 25
	/// December" and "Tuesday 29 December".
	/// </summary>
	[GeneratedRegex(@"<td>(?<usual>\w+ \d{1,2} \w+)[^<]*</td>\s*<td>(?<new>\w+ \d{1,2} \w+)[^<]*</td>")]
	private static partial Regex ChristmasChangeRegex();

	/// <summary>
	/// Regex for the paragraph after the table of Christmas changes, which says when collections return to normal.
	/// </summary>
	[GeneratedRegex(@"New collection day.*?</table>\s*(?<normal><p>.*?</p>)", RegexOptions.Singleline)]
	private static partial Regex ReturnToNormalRegex();

	/// <summary>
	/// Regex for the paragraph under the garden waste suspension heading.
	/// </summary>
	[GeneratedRegex(@"<h2>Garden waste suspension</h2>\s*(?<suspension><p>.*?</p>)", RegexOptions.Singleline)]
	private static partial Regex GardenWasteSuspensionRegex();

	/// <inheritdoc/>
	protected override IReadOnlyCollection<Bin> BinTypes => [
		new()
		{
			Name = "Plastic & Metal Recycling",
			Colour = BinColour.White,
			Keys = [ "Recycling and Food" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Glass, Batteries, & Printer Cartridges Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling and Food" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Paper, Cardboard, & Cartons Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling and Food" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "Recycling and Food" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Brown,
			Keys = [ "Refuse" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden" ],
			Type = BinType.Sack,
		},
	];

	/// <inheritdoc/>
	/// <remarks>
	/// The council's lookup only shows each bin's next collection, so it can't yet be seen whether it will show the new
	/// days, and the changes run on from one day to the next (Tuesday to Thursday, then Thursday to Monday). Moving the
	/// dates here could move a collection twice, so the changes are shown as a notice instead.
	/// </remarks>
	protected override Notice? ParseChristmasNotice(string content)
	{
		var rawChanges = ChristmasChangeRegex().Matches(content);

		if (rawChanges.Count == 0)
		{
			return null;
		}

		// Iterate through each changed collection day, and describe its new day
		var changes = new List<string>();
		var lastNewDate = DateOnly.MinValue;
		foreach (Match rawChange in rawChanges)
		{
			// The table has no years, so the weekday picks the year
			var usual = DateUtilities.ParseDateInferringYear(rawChange.Groups["usual"].Value, "dddd d MMMM");
			var newDate = DateUtilities.ParseDateInferringYear(rawChange.Groups["new"].Value, "dddd d MMMM");

			changes.Add(string.Create(CultureInfo.InvariantCulture, $"<li>{usual:dddd d MMMM} collections move to {newDate:dddd d MMMM}</li>"));

			if (newDate > lastNewDate)
			{
				lastNewDate = newDate;
			}
		}

		var html = $"<p>Refuse and recycling collection days change over Christmas and New Year:</p><ul>{string.Concat(changes)}</ul>";
		html += ReturnToNormalRegex().Match(content).Groups["normal"].Value;
		html += GardenWasteSuspensionRegex().Match(content).Groups["suspension"].Value;

		return NoticeUtilities.CreateNotice(html, new(ChristmasChangesUrl!), lastNewDate);
	}
}
