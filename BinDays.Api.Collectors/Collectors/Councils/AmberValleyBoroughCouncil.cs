namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Amber Valley Borough Council.
/// </summary>
internal sealed partial class AmberValleyBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Amber Valley Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.ambervalley.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "amber-valley";

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Green,
			Keys = [ "refuseNextDate" ],
		},
		new()
		{
			Name = "Paper, Plastic, Cans & Cardboard Recycling",
			Colour = BinColour.Grey,
			Keys = [ "recyclingNextDate" ],
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Black,
			Keys = [ "recyclingNextDate" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "greenNextDate" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "NextFoodDate" ],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// The council's page of Christmas and New Year collection changes.
	/// </summary>
	private const string _christmasChangesUrl = "https://www.ambervalley.gov.uk/rubbish-waste-and-recycling/collections-over-christmas-and-adverse-weather/collection-dates-over-christmas-and-new-year";

	/// <summary>
	/// The collection date field each table on the Christmas changes page is for, keyed by the table's heading.
	/// </summary>
	private static readonly Dictionary<string, string> _christmasChangesServices = new(StringComparer.OrdinalIgnoreCase)
	{
		{ "Refuse", "refuseNextDate" },
		{ "Recycling", "recyclingNextDate" },
	};

	/// <summary>
	/// Regex for each table of changes on the Christmas changes page, with the service from its heading.
	/// </summary>
	[GeneratedRegex(@"<h2>(?:(?!</h2>).)*?(?<service>Refuse|Recycling)[^<]*?collections.*?</h2>\s*<table.*?</table>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
	private static partial Regex ChristmasChangesTableRegex();

	/// <summary>
	/// Regex for the normal and revised collection day cells of each row in a table of Christmas changes.
	/// </summary>
	[GeneratedRegex(@"<tr[^>]*>\s*<td[^>]*>(?<normal>.*?)</td>\s*<td[^>]*>(?<revised>.*?)</td>\s*</tr>", RegexOptions.Singleline)]
	private static partial Regex ChristmasChangesRowRegex();

	/// <summary>
	/// Regex for a normal collection day, e.g. "Monday 21 December" or "Friday 01 January 2027".
	/// </summary>
	[GeneratedRegex(@"(?<weekday>[A-Za-z]+day) (?<day>\d{1,2}) (?<month>[A-Za-z]+)(?: (?<year>\d{4}))?")]
	private static partial Regex NormalCollectionDayRegex();

	/// <summary>
	/// Regex for the weekday and day of a revised collection day, e.g. "Saturday 19" in "Saturday 19 December (2 days
	/// early)", or "Thursday 31" in "Thursday 31 (1 day early)".
	/// </summary>
	[GeneratedRegex(@"(?<weekday>[A-Za-z]+day) (?<day>\d{1,2})\b")]
	private static partial Regex RevisedCollectionDayRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://info.ambervalley.gov.uk/WebServices/AVBCFeeds/GazetteerJSON.asmx/PropertyLookupFeed",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "srchText", postcode },
				}),
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in jsonDoc.RootElement.EnumerateArray())
			{
				var address = new Address
				{
					Property = rawAddress.GetProperty("addressComma").GetString()!,
					Postcode = postcode,
					Uid = rawAddress.GetProperty("uprn").GetString()!,
				};

				addresses.Add(address);
			}

			var getAddressesResponse = new GetAddressesResponse
			{
				Addresses = [.. addresses],
			};

			return getAddressesResponse;
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <inheritdoc/>
	public GetBinDaysResponse GetBinDays(Address address, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the Christmas collection changes
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _christmasChangesUrl,
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days, carrying the Christmas collection changes through
		else if (clientSideResponse.RequestId == 1)
		{
			var metadata = new Dictionary<string, string>();

			// The page is only there over the festive period, so there are no changes when it is missing
			if (clientSideResponse.IsSuccessStatusCode)
			{
				foreach (var (service, revisedCollectionDays) in ParseChristmasChanges(clientSideResponse.Content))
				{
					metadata[service] = string.Join(';', revisedCollectionDays.Select(revisedCollectionDay => $"{revisedCollectionDay.Key:yyyy-MM-dd}>{revisedCollectionDay.Value:yyyy-MM-dd}"));
				}
			}

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"https://info.ambervalley.gov.uk/WebServices/AVBCFeeds/WasteCollectionJSON.asmx/GetCollectionDetailsByUPRN?uprn={address.Uid}",
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata = metadata,
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 2)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			// Iterate through each collection date field, and create a new bin day object
			var binDays = new List<BinDay>();
			var isChanged = false;
			var lastRevisedDate = DateOnly.MinValue;
			foreach (var service in new[] { "refuseNextDate", "recyclingNextDate", "greenNextDate", "NextFoodDate" })
			{
				var collectionDate = jsonDoc.RootElement.GetProperty(service).GetString()!;

				// Skip services the property does not have (placeholder date)
				if (collectionDate == "0001-01-01T00:00:00")
				{
					continue;
				}

				// Parse the date (e.g. "2026-10-15T00:00:00")
				var date = DateUtilities.ParseDateExact(collectionDate, "yyyy-MM-ddTHH:mm:ss");

				// The lookup keeps the normal dates over Christmas and New Year, and the council only publishes the
				// revised dates as tables on its website (and in each round's calendar PDF), so move the collection to
				// its revised day
				var isMoved = false;
				if (clientSideResponse.Options.Metadata.TryGetValue(service, out var rawRevisedCollectionDays))
				{
					foreach (var rawRevisedCollectionDay in rawRevisedCollectionDays.Split(';', StringSplitOptions.RemoveEmptyEntries))
					{
						var revisedCollectionDayParts = rawRevisedCollectionDay.Split('>', 2);
						var revisedDate = DateUtilities.ParseDateExact(revisedCollectionDayParts[1], "yyyy-MM-dd");

						if (revisedDate > lastRevisedDate)
						{
							lastRevisedDate = revisedDate;
						}

						if (!isMoved && DateUtilities.ParseDateExact(revisedCollectionDayParts[0], "yyyy-MM-dd") == date)
						{
							date = revisedDate;
							isMoved = true;
							isChanged = true;
						}
					}
				}

				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, service);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = matchedBinTypes,
				};

				binDays.Add(binDay);
			}

			Notice? notice = null;
			if (isChanged)
			{
				notice = NoticeUtilities.CreateNotice(
					"<p>Some collection days change over Christmas and New Year.</p><p>The dates shown already include these changes.</p>",
					new(_christmasChangesUrl),
					lastRevisedDate
				);
			}

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays),
				Notices = notice != null ? [notice] : null,
			};

			return getBinDaysResponse;
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// Parses the tables of Christmas and New Year collection changes into the revised day of each changed normal day.
	/// </summary>
	/// <param name="content">The Christmas changes page.</param>
	/// <returns>The revised day of each changed normal day, keyed by the collection date field the table is for.</returns>
	private static Dictionary<string, Dictionary<DateOnly, DateOnly>> ParseChristmasChanges(string content)
	{
		var christmasChanges = new Dictionary<string, Dictionary<DateOnly, DateOnly>>();

		// Iterate through each table, and pair each changed normal day with its revised day
		foreach (Match rawTable in ChristmasChangesTableRegex().Matches(content))
		{
			var revisedCollectionDays = new Dictionary<DateOnly, DateOnly>();
			foreach (Match rawRow in ChristmasChangesRowRegex().Matches(rawTable.Value))
			{
				var normalText = NoticeUtilities.ConvertHtmlToText(rawRow.Groups["normal"].Value);
				var revisedText = NoticeUtilities.ConvertHtmlToText(rawRow.Groups["revised"].Value);

				// Skip spacer rows, and days that are not changed
				var normalMatch = NormalCollectionDayRegex().Match(normalText);
				var revisedMatch = RevisedCollectionDayRegex().Match(revisedText);
				if (!normalMatch.Success || !revisedMatch.Success || revisedText.Contains("no change", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}

				var normal = ParseNormalCollectionDay(normalMatch);
				var revisedWeekday = Enum.Parse<DayOfWeek>(revisedMatch.Groups["weekday"].Value, true);
				var revisedDay = int.Parse(revisedMatch.Groups["day"].Value, CultureInfo.InvariantCulture);

				// The revised day often has no month or year (e.g. "Thursday 31"), so take the day within a week of the
				// normal day with the published weekday and day of the month
				var revised = Enumerable.Range(-7, 15)
					.Select(offset => normal.AddDays(offset))
					.Single(date => date.Day == revisedDay && date.DayOfWeek == revisedWeekday);

				revisedCollectionDays[normal] = revised;
			}

			christmasChanges[_christmasChangesServices[rawTable.Groups["service"].Value]] = revisedCollectionDays;
		}

		return christmasChanges;
	}

	/// <summary>
	/// Parses a normal collection day from the Christmas changes page, most of which have no year (e.g. "Monday 21
	/// December").
	/// </summary>
	/// <param name="normalMatch">The match of the normal collection day.</param>
	/// <returns>The normal collection day.</returns>
	private static DateOnly ParseNormalCollectionDay(Match normalMatch)
	{
		var normal = $"{normalMatch.Groups["weekday"].Value} {normalMatch.Groups["day"].Value} {normalMatch.Groups["month"].Value}";

		if (normalMatch.Groups["year"].Success)
		{
			return DateUtilities.ParseDateExact($"{normal} {normalMatch.Groups["year"].Value}", "dddd d MMMM yyyy");
		}

		// The weekday picks the year, so a table left over from an earlier Christmas never matches this year's dates
		return DateUtilities.ParseDateInferringYear(normal, "dddd d MMMM");
	}
}
