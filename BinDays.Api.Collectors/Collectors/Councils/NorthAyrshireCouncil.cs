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
/// Collector implementation for North Ayrshire Council.
/// </summary>
internal sealed partial class NorthAyrshireCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "North Ayrshire Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.north-ayrshire.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "north-ayrshire";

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
			Colour = BinColour.Grey,
			Keys = [ "GREY_DATE_TEXT" ],
		},
		new()
		{
			Name = "Paper and Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "BLUE_DATE_TEXT" ],
		},
		new()
		{
			Name = "Glass, Metals and Plastic Recycling",
			Colour = BinColour.Purple,
			Keys = [ "PURPLE_DATE_TEXT" ],
		},
		new()
		{
			Name = "Garden and Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "BROWN_DATE_TEXT" ],
		},
	];

	/// <summary>
	/// The base URL for North Ayrshire ArcGIS map services.
	/// </summary>
	private const string _mapsApiBaseUrl = "https://www.maps.north-ayrshire.gov.uk/arcgis/rest/services";

	/// <summary>
	/// The council's service alerts page, which has the festive collection changes.
	/// </summary>
	private const string _festiveChangesUrl = "https://www.north-ayrshire.gov.uk/service-alerts";

	/// <summary>
	/// Regex for the festive domestic bin collections section of the service alerts page, up to the next section.
	/// </summary>
	[GeneratedRegex(@"Festive domestic bin collections</h2>(?<section>.*?)(?:<h2|$)", RegexOptions.Singleline)]
	private static partial Regex FestiveSectionRegex();

	/// <summary>
	/// Regex for the Arran part of the festive section, after its heading.
	/// </summary>
	[GeneratedRegex(@">Arran</h3>(?<arran>.*)", RegexOptions.Singleline)]
	private static partial Regex ArranRegex();

	/// <summary>
	/// Regex for the mainland and Cumbrae rescheduled collections, e.g. "Bins due for collection on Friday 25 December
	/// are rescheduled to Sunday 27 December".
	/// </summary>
	[GeneratedRegex(@"due for collection on [A-Za-z]+ (?<normal>\d{1,2} [A-Za-z]+) are rescheduled to [A-Za-z]+ (?<revised>\d{1,2} [A-Za-z]+)")]
	private static partial Regex MainlandChangeRegex();

	/// <summary>
	/// Regex for the Arran rescheduled collections, e.g. "Monday 28 December collections are rescheduled to Tuesday 29
	/// December" or "Tuesday 29 collections are rescheduled to Wednesday 30", where the month is left out.
	/// </summary>
	[GeneratedRegex(@"<li[^>]*>[A-Za-z]+ (?<normalDay>\d{1,2})(?: (?<normalMonth>[A-Za-z]+))? collections are rescheduled to [A-Za-z]+ (?<revisedDay>\d{1,2})(?: (?<revisedMonth>[A-Za-z]+))?\s*</li>")]
	private static partial Regex ArranChangeRegex();

	/// <summary>
	/// Regex for the last brown bin collection and the day the service recommences, e.g. "The last collection of
	/// domestic brown bins for residents in 2026 will be Thursday 24 December 2026, this service will recommence on
	/// Monday 11 January 2027".
	/// </summary>
	[GeneratedRegex(@"last collection of domestic brown bins[^<]*? will be [A-Za-z]+ (?<last>\d{1,2} [A-Za-z]+ \d{4}), this service will recommence on [A-Za-z]+ (?<resume>\d{1,2} [A-Za-z]+ \d{4})")]
	private static partial Regex BrownBinPauseRegex();

	/// <summary>
	/// Regex for runs of whitespace, including non-breaking spaces.
	/// </summary>
	[GeneratedRegex(@"(?:\s|&nbsp;)+")]
	private static partial Regex WhitespaceRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_mapsApiBaseUrl}/AGOL/CAG_VIEW/MapServer/0/query?f=json&outFields=ADDRESS,UPRN&returnGeometry=false&where=UPPER(ADDRESS)%20LIKE%20'%25{postcode}%25'",
				Method = "GET",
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
			var rawAddresses = jsonDoc.RootElement.GetProperty("features");

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in rawAddresses.EnumerateArray())
			{
				var attributes = rawAddress.GetProperty("attributes");
				var uprn = long.Parse(
					attributes.GetProperty("UPRN").GetString()!,
					CultureInfo.InvariantCulture
				).ToString(CultureInfo.InvariantCulture);

				var address = new Address
				{
					Property = attributes.GetProperty("ADDRESS").GetString()!.Trim(),
					Postcode = postcode,
					Uid = uprn,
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
		// Prepare client-side request for getting the festive collection changes
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _festiveChangesUrl,
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 1)
		{
			// The changes page is optional, so a failed request just means no changes are applied
			var festiveChanges = clientSideResponse.IsSuccessStatusCode
				? ParseFestiveChanges(clientSideResponse.Content, IsOnArran(address))
				: new FestiveChanges([], null);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{_mapsApiBaseUrl}/AGOL/YourLocationLive/MapServer/8/query?f=json&outFields=BLUE_DATE_TEXT,GREY_DATE_TEXT,PURPLE_DATE_TEXT,BROWN_DATE_TEXT&returnGeometry=false&where=UPRN%20=%20'{address.Uid!}'",
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "changedCollectionDays", string.Join(';', festiveChanges.ChangedCollectionDays.Select(day => $"{day.Normal:yyyy-MM-dd}>{day.Revised:yyyy-MM-dd}")) },
						{ "brownBinPause", festiveChanges.BrownBinPause is { } pause ? $"{pause.LastCollection:yyyy-MM-dd}>{pause.Recommences:yyyy-MM-dd}" : string.Empty },
						{ NoticeUtilities.MetadataKey, NoticeUtilities.ToMetadataValue(CreateNotice(festiveChanges)) },
					},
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
			var attributes = jsonDoc.RootElement.GetProperty("features")[0].GetProperty("attributes");

			var rawCollections = new[]
			{
				(Service: "BROWN_DATE_TEXT", Date: attributes.GetProperty("BROWN_DATE_TEXT").GetString()),
				(Service: "GREY_DATE_TEXT", Date: attributes.GetProperty("GREY_DATE_TEXT").GetString()),
				(Service: "BLUE_DATE_TEXT", Date: attributes.GetProperty("BLUE_DATE_TEXT").GetString()),
				(Service: "PURPLE_DATE_TEXT", Date: attributes.GetProperty("PURPLE_DATE_TEXT").GetString()),
			};

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var (Service, Date) in rawCollections)
			{
				if (string.IsNullOrWhiteSpace(Date))
				{
					continue;
				}

				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, Service);

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(Date, "dd/MM/yyyy"),
					Address = address,
					Bins = matchedBins,
				};

				binDays.Add(binDay);
			}

			binDays = ApplyFestiveChanges(binDays, address, clientSideResponse.Options.Metadata);

			var notice = NoticeUtilities.GetFromMetadata(clientSideResponse);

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
	/// A collection the council moves for Christmas or New Year.
	/// </summary>
	/// <param name="Normal">The normal collection date.</param>
	/// <param name="Revised">The rescheduled collection date.</param>
	private sealed record ChangedCollectionDay(DateOnly Normal, DateOnly Revised);

	/// <summary>
	/// The festive pause in brown bin collections.
	/// </summary>
	/// <param name="LastCollection">The last brown bin collection before the pause.</param>
	/// <param name="Recommences">The day brown bin collections recommence.</param>
	private sealed record BrownBinPause(DateOnly LastCollection, DateOnly Recommences);

	/// <summary>
	/// The council's festive changes for an address.
	/// </summary>
	/// <param name="ChangedCollectionDays">The changed collection days.</param>
	/// <param name="BrownBinPause">The brown bin pause, or null if there is none.</param>
	private sealed record FestiveChanges(IReadOnlyCollection<ChangedCollectionDay> ChangedCollectionDays, BrownBinPause? BrownBinPause);

	/// <summary>
	/// Gets whether an address is on Arran, which has its own festive changes.
	/// </summary>
	/// <param name="address">The address.</param>
	/// <returns>Whether the address is on Arran.</returns>
	private static bool IsOnArran(Address address) => address.Postcode!.StartsWith("KA27", StringComparison.OrdinalIgnoreCase);

	/// <summary>
	/// Parses the festive changes for an address from the council's service alerts page.
	/// </summary>
	/// <remarks>
	/// The mainland and Cumbrae changes, and the brown bin pause, are listed first, then Arran's changes. The changed
	/// days have no year, so they take it from the brown bin pause (the year of its last collection for December, and
	/// the next year otherwise), and without it nothing is applied, so last year's changes are never applied. Arran's
	/// days may leave out the month, in which case it is the month of the day before. The brown bin pause is only
	/// stated for the mainland and Cumbrae.
	/// </remarks>
	/// <param name="content">The service alerts page.</param>
	/// <param name="isOnArran">Whether the address is on Arran.</param>
	/// <returns>The changed collection days and the brown bin pause that apply to the address.</returns>
	private static FestiveChanges ParseFestiveChanges(string content, bool isOnArran)
	{
		content = WhitespaceRegex().Replace(content, " ");

		var sectionMatch = FestiveSectionRegex().Match(content);
		if (!sectionMatch.Success)
		{
			return new FestiveChanges([], null);
		}

		var section = sectionMatch.Groups["section"].Value;

		var brownBinPauseMatch = BrownBinPauseRegex().Match(section);
		if (!brownBinPauseMatch.Success)
		{
			return new FestiveChanges([], null);
		}

		var brownBinPause = new BrownBinPause(
			DateUtilities.ParseDateExact(brownBinPauseMatch.Groups["last"].Value, "d MMMM yyyy"),
			DateUtilities.ParseDateExact(brownBinPauseMatch.Groups["resume"].Value, "d MMMM yyyy")
		);

		var startYear = brownBinPause.LastCollection.Year;
		var arranMatch = ArranRegex().Match(section);
		var changedCollectionDays = new List<ChangedCollectionDay>();

		if (isOnArran)
		{
			if (!arranMatch.Success)
			{
				return new FestiveChanges([], null);
			}

			var month = string.Empty;
			foreach (Match arranChange in ArranChangeRegex().Matches(arranMatch.Groups["arran"].Value))
			{
				month = arranChange.Groups["normalMonth"].Success ? arranChange.Groups["normalMonth"].Value : month;
				var normal = ParseFestiveDate($"{arranChange.Groups["normalDay"].Value} {month}", startYear);

				month = arranChange.Groups["revisedMonth"].Success ? arranChange.Groups["revisedMonth"].Value : month;
				var revised = ParseFestiveDate($"{arranChange.Groups["revisedDay"].Value} {month}", startYear);

				changedCollectionDays.Add(new(normal, revised));
			}

			return new FestiveChanges(changedCollectionDays, null);
		}

		var mainland = arranMatch.Success ? section[..arranMatch.Index] : section;
		foreach (Match mainlandChange in MainlandChangeRegex().Matches(mainland))
		{
			changedCollectionDays.Add(new(
				ParseFestiveDate(mainlandChange.Groups["normal"].Value, startYear),
				ParseFestiveDate(mainlandChange.Groups["revised"].Value, startYear)
			));
		}

		return new FestiveChanges(changedCollectionDays, brownBinPause);
	}

	/// <summary>
	/// Parses a day and month from the festive changes, e.g. "25 December".
	/// </summary>
	/// <param name="dayAndMonth">The day and month.</param>
	/// <param name="startYear">The year of the Christmas the changes are for.</param>
	/// <returns>The date.</returns>
	private static DateOnly ParseFestiveDate(string dayAndMonth, int startYear)
	{
		var date = DateUtilities.ParseDateExact($"{dayAndMonth} {startYear}", "d MMMM yyyy");

		return date.Month == 12 ? date : date.AddYears(1);
	}

	/// <summary>
	/// Applies the festive changes carried in the metadata to the bin days.
	/// </summary>
	/// <remarks>
	/// Changes are only published on the council's website, so brown bins due during the pause are removed, and each
	/// other collection on a normal day is moved to its rescheduled day, once. The lookup only gives the next date for
	/// each bin, so it can't show whether the council has already applied the changes; it has shown the normal days so
	/// far, e.g. Friday 25 December.
	/// </remarks>
	/// <param name="binDays">The bin days.</param>
	/// <param name="address">The address.</param>
	/// <param name="metadata">The metadata carrying the changes.</param>
	/// <returns>The bin days with the changes applied.</returns>
	private static List<BinDay> ApplyFestiveChanges(List<BinDay> binDays, Address address, Dictionary<string, string> metadata)
	{
		var rawBrownBinPause = metadata["brownBinPause"];
		if (rawBrownBinPause.Length > 0)
		{
			var brownBinPauseParts = rawBrownBinPause.Split('>', 2);
			var lastCollection = DateUtilities.ParseDateExact(brownBinPauseParts[0], "yyyy-MM-dd");
			var recommences = DateUtilities.ParseDateExact(brownBinPauseParts[1], "yyyy-MM-dd");

			binDays = [.. binDays.Where(binDay => !(binDay.Bins.Any(bin => bin.Name == "Garden and Food Waste") && binDay.Date > lastCollection && binDay.Date < recommences))];
		}

		var changedCollectionDays = new Dictionary<DateOnly, DateOnly>();
		foreach (var rawChangedCollectionDay in metadata["changedCollectionDays"].Split(';', StringSplitOptions.RemoveEmptyEntries))
		{
			var changedCollectionDayParts = rawChangedCollectionDay.Split('>', 2);
			changedCollectionDays[DateUtilities.ParseDateExact(changedCollectionDayParts[0], "yyyy-MM-dd")] = DateUtilities.ParseDateExact(changedCollectionDayParts[1], "yyyy-MM-dd");
		}

		return [.. binDays.Select(binDay => changedCollectionDays.TryGetValue(binDay.Date, out var revised)
			? new BinDay { Date = revised, Address = address, Bins = binDay.Bins }
			: binDay)];
	}

	/// <summary>
	/// Creates the notice saying the dates shown include the council's festive changes.
	/// </summary>
	/// <remarks>
	/// The changes are already applied to the dates shown, so they aren't listed, as a listed change from a normal day
	/// would read as a further change to a date that has already moved.
	/// </remarks>
	/// <param name="festiveChanges">The festive changes.</param>
	/// <returns>The notice, or null if there are no changes.</returns>
	private static Notice? CreateNotice(FestiveChanges festiveChanges)
	{
		if (festiveChanges.ChangedCollectionDays.Count == 0 && festiveChanges.BrownBinPause == null)
		{
			return null;
		}

		var paragraphs = new List<string>();
		var dates = new List<DateOnly>();

		if (festiveChanges.ChangedCollectionDays.Count > 0)
		{
			paragraphs.Add("Some collection days change over Christmas and New Year.");
			paragraphs.Add("The dates shown already include these changes.");
			dates.AddRange(festiveChanges.ChangedCollectionDays.Select(day => day.Revised));
		}

		if (festiveChanges.BrownBinPause is { } pause)
		{
			paragraphs.Add(string.Create(CultureInfo.InvariantCulture, $"The last brown bin collection is on {pause.LastCollection:dddd d MMMM}, and brown bin collections restart on {pause.Recommences:dddd d MMMM}."));
			dates.Add(pause.Recommences);
		}

		return NoticeUtilities.CreateNotice(
			string.Concat(paragraphs.Select(paragraph => $"<p>{paragraph}</p>")),
			new(_festiveChangesUrl),
			dates.Max()
		);
	}
}
