namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Waverley Borough Council.
/// </summary>
internal sealed partial class WaverleyBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Waverley Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.waverley.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "waverley";

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.HandledByCollector;

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Domestic Waste Collection Service" ],
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling Collection Service" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden Waste Collection Service" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food Waste Collection Service" ],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// The base URL for the Waverley collection service.
	/// </summary>
	private const string _baseUrl = "https://wav-wrp.whitespacews.com";

	/// <summary>
	/// Regex for extracting the track identifier.
	/// </summary>
	[GeneratedRegex(@"https://wav-wrp\.whitespacews\.com\?Track=(?<track>[^&""]+)&serviceID=A&seq=1")]
	private static partial Regex TrackRegex();

	/// <summary>
	/// Regex for extracting addresses and indices.
	/// </summary>
	[GeneratedRegex(@"href=""mop\.php\?Track=[^""]*&serviceID=A&seq=3&pIndex=(?<pIndex>\d+)""[^>]*>\s*(?<address>[^<]+)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for extracting bin collection dates and services.
	/// </summary>
	[GeneratedRegex(@"<p class=""colordarkblue fontfamilyArial fontsize12rem "">(?<date>\d{2}/\d{2}/\d{4})</p>\s*</li>\s*<li[^>]*>\s*<p class=""colordarkblue fontfamilyArial fontsize12rem "">(?<service>[^<]+)</p>", RegexOptions.Singleline)]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// The council's bin collection day page, which has the Christmas and New Year changes.
	/// </summary>
	private const string _christmasChangesUrl = "https://www.waverley.gov.uk/bins-garden-waste-and-recycling/check-your-bin-collection-day";

	/// <summary>
	/// Regex for HTML comments, which can hide old tables on the changes page.
	/// </summary>
	[GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)]
	private static partial Regex HtmlCommentRegex();

	/// <summary>
	/// Regex for the first year of the Christmas period the changes are for, e.g. "2026" in "Christmas and New Year
	/// period 2026 to 2027".
	/// </summary>
	[GeneratedRegex(@"Christmas and New Year period (?<year>\d{4}) to \d{4}")]
	private static partial Regex ChristmasChangesYearRegex();

	/// <summary>
	/// Regex for the table of usual and revised collection days.
	/// </summary>
	[GeneratedRegex(@"<table[^>]*>(?:(?!</table>).)*?Revised collection day.*?</table>", RegexOptions.Singleline)]
	private static partial Regex ChangedCollectionDaysTableRegex();

	/// <summary>
	/// Regex for the rows of a table.
	/// </summary>
	[GeneratedRegex(@"<tr[^>]*>(?<row>.*?)</tr>", RegexOptions.Singleline)]
	private static partial Regex TableRowRegex();

	/// <summary>
	/// Regex for the cells of a table row.
	/// </summary>
	[GeneratedRegex(@"<td[^>]*>(?<cell>.*?)</td>", RegexOptions.Singleline)]
	private static partial Regex TableCellRegex();

	/// <summary>
	/// Regex for the day and month of a table cell, e.g. "25 December" in "Friday 25 December (Christmas Day)". The
	/// weekday is skipped, and a cell without a date, such as "No change", doesn't match.
	/// </summary>
	[GeneratedRegex(@"^[A-Za-z]+ (?<date>\d{1,2} (?:January|February|March|April|May|June|July|August|September|October|November|December))\b")]
	private static partial Regex TableDateRegex();

	/// <summary>
	/// Regex for the dates there are no garden waste collections between, e.g. "no garden waste collections from 21
	/// December 2026 to 1 January 2027".
	/// </summary>
	[GeneratedRegex(@"no garden waste collections from (?<from>\d{1,2} [A-Za-z]+ \d{4}) to (?<until>\d{1,2} [A-Za-z]+ \d{4})")]
	private static partial Regex GardenWasteSuspensionRegex();

	/// <summary>
	/// Regex for HTML tags.
	/// </summary>
	[GeneratedRegex(@"<[^>]+>")]
	private static partial Regex HtmlTagRegex();

	/// <summary>
	/// Regex for runs of whitespace, including non-breaking spaces.
	/// </summary>
	[GeneratedRegex(@"(?:\s|&nbsp;)+")]
	private static partial Regex WhitespaceRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the landing page
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/",
				Method = "GET",
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for address lookup
		else if (clientSideResponse.RequestId == 1)
		{
			var track = TrackRegex().Match(clientSideResponse.Content).Groups["track"].Value;

			var requestBody = $"address_postcode={Uri.EscapeDataString(postcode)}";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{_baseUrl}/mop.php?serviceID=A&Track={track}&seq=2",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = requestBody,
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 2)
		{
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var pIndex = rawAddress.Groups["pIndex"].Value;
				var addressText = rawAddress.Groups["address"].Value.Trim();

				var address = new Address
				{
					Property = addressText,
					Postcode = postcode,
					Uid = pIndex,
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
		var pIndex = address.Uid!;

		// Prepare client-side request for getting the Christmas collection day changes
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
		// Prepare client-side request for getting the landing page
		else if (clientSideResponse.RequestId == 1)
		{
			// The changes page is optional, so a failed request just means no changes are applied
			var christmasChanges = clientSideResponse.IsSuccessStatusCode
				? ParseChristmasChanges(clientSideResponse.Content)
				: new ChristmasChanges([], null);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{_baseUrl}/",
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "changedCollectionDays", string.Join(';', christmasChanges.ChangedCollectionDays.Select(day => $"{day.Normal:yyyy-MM-dd}>{day.Revised:yyyy-MM-dd}")) },
						{ "gardenWasteSuspension", christmasChanges.GardenWasteSuspension is { } suspension ? $"{suspension.From:yyyy-MM-dd}>{suspension.Until:yyyy-MM-dd}" : string.Empty },
						{ NoticeUtilities.MetadataKey, NoticeUtilities.ToMetadataValue(CreateNotice(christmasChanges)) },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for address lookup
		else if (clientSideResponse.RequestId == 2)
		{
			var track = TrackRegex().Match(clientSideResponse.Content).Groups["track"].Value;

			var requestBody = $"address_postcode={Uri.EscapeDataString(address.Postcode!)}";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = $"{_baseUrl}/mop.php?serviceID=A&Track={track}&seq=2",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = requestBody,
				Options = new ClientSideOptions
				{
					Metadata = new(clientSideResponse.Options.Metadata)
					{
						{ "track", track },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for bin collection details
		else if (clientSideResponse.RequestId == 3)
		{
			var track = clientSideResponse.Options.Metadata["track"];

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 4,
				Url = $"{_baseUrl}/mop.php?Track={track}&serviceID=A&seq=3&pIndex={pIndex}",
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata = clientSideResponse.Options.Metadata,
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 4)
		{
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<(string Service, BinDay BinDay)>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var dateText = rawBinDay.Groups["date"].Value;
				var service = rawBinDay.Groups["service"].Value.Trim();

				var date = DateUtilities.ParseDateExact(dateText, "dd/MM/yyyy");

				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, service);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = matchedBins,
				};

				binDays.Add((service, binDay));
			}

			binDays = ApplyChristmasChanges(binDays, address, clientSideResponse.Options.Metadata);

			var notice = NoticeUtilities.GetFromMetadata(clientSideResponse);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays.Select(binDay => binDay.BinDay)),
				Notices = notice != null ? [notice] : null,
			};

			return getBinDaysResponse;
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// A collection the council moves for Christmas or New Year.
	/// </summary>
	/// <param name="Normal">The normal collection date.</param>
	/// <param name="Revised">The revised collection date.</param>
	private sealed record ChangedCollectionDay(DateOnly Normal, DateOnly Revised);

	/// <summary>
	/// The dates there are no garden waste collections between, inclusive.
	/// </summary>
	/// <param name="From">The first date with no garden waste collections.</param>
	/// <param name="Until">The last date with no garden waste collections.</param>
	private sealed record GardenWasteSuspension(DateOnly From, DateOnly Until);

	/// <summary>
	/// The council's Christmas and New Year changes.
	/// </summary>
	/// <param name="ChangedCollectionDays">The changed collection days.</param>
	/// <param name="GardenWasteSuspension">The garden waste suspension, or null if there is none.</param>
	private sealed record ChristmasChanges(IReadOnlyCollection<ChangedCollectionDay> ChangedCollectionDays, GardenWasteSuspension? GardenWasteSuspension);

	/// <summary>
	/// Parses the Christmas and New Year changes from the council's bin collection day page.
	/// </summary>
	/// <remarks>
	/// The table's days have no year, so the changed days are only parsed when the page says which Christmas they are
	/// for, and last year's table is never applied. A day in December is in that year, and any other day is in the next
	/// year.
	/// </remarks>
	/// <param name="content">The bin collection day page.</param>
	/// <returns>The changed collection days and the garden waste suspension.</returns>
	private static ChristmasChanges ParseChristmasChanges(string content)
	{
		content = WhitespaceRegex().Replace(HtmlCommentRegex().Replace(content, string.Empty), " ");
		var text = WhitespaceRegex().Replace(HtmlTagRegex().Replace(content, " "), " ");

		var changedCollectionDays = new List<ChangedCollectionDay>();

		var yearMatch = ChristmasChangesYearRegex().Match(text);
		var tableMatch = ChangedCollectionDaysTableRegex().Match(content);
		if (yearMatch.Success && tableMatch.Success)
		{
			var startYear = int.Parse(yearMatch.Groups["year"].Value, CultureInfo.InvariantCulture);

			foreach (Match row in TableRowRegex().Matches(tableMatch.Value))
			{
				var cells = TableCellRegex().Matches(row.Groups["row"].Value)
					.Select(cell => TableDateRegex().Match(HtmlTagRegex().Replace(cell.Groups["cell"].Value, string.Empty).Trim()))
					.ToList();

				if (cells.Count != 2 || !cells[0].Success || !cells[1].Success)
				{
					continue;
				}

				changedCollectionDays.Add(new(
					ParseTableDate(cells[0].Groups["date"].Value, startYear),
					ParseTableDate(cells[1].Groups["date"].Value, startYear)
				));
			}
		}

		GardenWasteSuspension? gardenWasteSuspension = null;

		var suspensionMatch = GardenWasteSuspensionRegex().Match(text);
		if (suspensionMatch.Success)
		{
			gardenWasteSuspension = new(
				DateUtilities.ParseDateExact(suspensionMatch.Groups["from"].Value, "d MMMM yyyy"),
				DateUtilities.ParseDateExact(suspensionMatch.Groups["until"].Value, "d MMMM yyyy")
			);
		}

		return new ChristmasChanges(changedCollectionDays, gardenWasteSuspension);
	}

	/// <summary>
	/// Parses a day and month from the changes table, e.g. "25 December".
	/// </summary>
	/// <param name="dayAndMonth">The day and month.</param>
	/// <param name="startYear">The first year of the Christmas period.</param>
	/// <returns>The date.</returns>
	private static DateOnly ParseTableDate(string dayAndMonth, int startYear)
	{
		var date = DateUtilities.ParseDateExact($"{dayAndMonth} {startYear}", "d MMMM yyyy");

		return date.Month == 12 ? date : date.AddYears(1);
	}

	/// <summary>
	/// Applies the Christmas and New Year changes carried in the metadata to the bin days.
	/// </summary>
	/// <remarks>
	/// Changes are only published on the council's website, so garden waste due while collections are suspended is
	/// removed, and each rubbish, recycling and food waste collection on a normal day is moved to its revised day, once.
	/// The table doesn't cover garden waste, so it isn't moved. Each service is normally collected on the same weekday,
	/// so a service listed on more than one weekday means the lookup already has the revised days, and they are left as
	/// listed.
	/// </remarks>
	/// <param name="binDays">The bin days, with the service each is for.</param>
	/// <param name="address">The address.</param>
	/// <param name="metadata">The metadata carrying the changes.</param>
	/// <returns>The bin days with the changes applied.</returns>
	private static List<(string Service, BinDay BinDay)> ApplyChristmasChanges(List<(string Service, BinDay BinDay)> binDays, Address address, Dictionary<string, string> metadata)
	{
		if (metadata.TryGetValue("gardenWasteSuspension", out var rawSuspension) && rawSuspension.Length > 0)
		{
			var suspensionParts = rawSuspension.Split('>', 2);
			var from = DateUtilities.ParseDateExact(suspensionParts[0], "yyyy-MM-dd");
			var until = DateUtilities.ParseDateExact(suspensionParts[1], "yyyy-MM-dd");

			binDays = [.. binDays.Where(binDay => !(binDay.BinDay.Bins.Any(bin => bin.Name == "Garden Waste") && binDay.BinDay.Date >= from && binDay.BinDay.Date <= until))];
		}

		var isRevisedInLookup = binDays
			.GroupBy(binDay => binDay.Service)
			.Any(service => service.Select(binDay => binDay.BinDay.Date.DayOfWeek).Distinct().Count() > 1);

		if (isRevisedInLookup || !metadata.TryGetValue("changedCollectionDays", out var rawChangedCollectionDays))
		{
			return binDays;
		}

		var changedCollectionDays = new Dictionary<DateOnly, DateOnly>();
		foreach (var rawChangedCollectionDay in rawChangedCollectionDays.Split(';', StringSplitOptions.RemoveEmptyEntries))
		{
			var changedCollectionDayParts = rawChangedCollectionDay.Split('>', 2);
			changedCollectionDays[DateUtilities.ParseDateExact(changedCollectionDayParts[0], "yyyy-MM-dd")] = DateUtilities.ParseDateExact(changedCollectionDayParts[1], "yyyy-MM-dd");
		}

		return [.. binDays.Select(binDay => !binDay.BinDay.Bins.Any(bin => bin.Name == "Garden Waste") && changedCollectionDays.TryGetValue(binDay.BinDay.Date, out var revised)
			? (binDay.Service, new BinDay { Date = revised, Address = address, Bins = binDay.BinDay.Bins })
			: binDay)];
	}

	/// <summary>
	/// Creates the notice saying the dates shown include the council's Christmas and New Year changes.
	/// </summary>
	/// <remarks>
	/// The changes are already applied to the dates shown, so they aren't listed, as a listed change from a usual day
	/// would read as a further change to a date that has already moved.
	/// </remarks>
	/// <param name="christmasChanges">The Christmas and New Year changes.</param>
	/// <returns>The notice, or null if there are no changes.</returns>
	private static Notice? CreateNotice(ChristmasChanges christmasChanges)
	{
		if (christmasChanges.ChangedCollectionDays.Count == 0 && christmasChanges.GardenWasteSuspension == null)
		{
			return null;
		}

		var paragraphs = new List<string>();
		var dates = new List<DateOnly>();

		if (christmasChanges.ChangedCollectionDays.Count > 0)
		{
			paragraphs.Add("Some collection days change over Christmas and New Year.");
			paragraphs.Add("The dates shown already include these changes.");
			dates.AddRange(christmasChanges.ChangedCollectionDays.Select(day => day.Revised));
		}

		if (christmasChanges.GardenWasteSuspension is { } suspension)
		{
			paragraphs.Add(string.Create(CultureInfo.InvariantCulture, $"There are no garden waste collections from {suspension.From:dddd d MMMM} to {suspension.Until:dddd d MMMM}."));
			dates.Add(suspension.Until);
		}

		return NoticeUtilities.CreateNotice(
			string.Concat(paragraphs.Select(paragraph => $"<p>{paragraph}</p>")),
			new(_christmasChangesUrl),
			dates.Max()
		);
	}
}
