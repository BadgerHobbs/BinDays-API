namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Oxford City Council.
/// </summary>
internal sealed partial class OxfordCityCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Oxford City Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.oxford.gov.uk/mybinday");

	/// <inheritdoc/>
	public override string GovUkId => "oxford";

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.HandledByCollector;

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes = [
		new()
		{
			Name = "Rubbish",
			Colour = BinColour.Green,
			Keys = [ "residual" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "recycling" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "garden" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "food" ],
		},
	];

	/// <summary>
	/// Regex for the session token value from an input field.
	/// </summary>
	[GeneratedRegex(@"name=""__token"" value=""([^""]+)""")]
	private static partial Regex TokenRegex();

	/// <summary>
	/// Regex for the addresses from the options elements.
	/// </summary>
	[GeneratedRegex(@"<option\s+value=""(?<uid>\d+)""[^>]*>\s*(?<address>.*?)\s*</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the bin days from the page elements.
	/// </summary>
	[GeneratedRegex(@"<p>\s*<img alt=""(?<binType>[^""]+)""[^>]*>\s*(?:Your next [^:]+ collections:\s*(?<collectionDates>[^<]+)|(?<collectionDates>No [^<]+? Collections at this Property))<\/p>")]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// The council's page of Christmas and New Year collection day changes.
	/// </summary>
	private const string _christmasChangesUrl = "https://www.oxford.gov.uk/recycling-waste/recycling-christmas/2";

	/// <summary>
	/// Regex for the first year in the caption of the Christmas changes table, e.g. "2026" in "Christmas and New Year
	/// 2026-27", which says which Christmas the table is for.
	/// </summary>
	[GeneratedRegex(@"<caption>[^<]*?(?<year>\d{4})-\d{2}[^<]*</caption>")]
	private static partial Regex ChristmasChangesYearRegex();

	/// <summary>
	/// Regex for the normal and revised collection days of each changed row in the Christmas changes table, e.g.
	/// "Friday 25 December" and "Monday 28 December". The weekday is skipped, as the council's weekdays aren't always
	/// right (e.g. "Friday 2 January 2027" is a Saturday), and a day may leave out its year.
	/// </summary>
	[GeneratedRegex(@"<td>[A-Za-z]+\s+(?<normal>\d{1,2}\s+(?:January|February|March|April|May|June|July|August|September|October|November|December))(?:\s+(?<normalYear>\d{4}))?\s*</td>\s*<td>[A-Za-z]+\s+(?<revised>\d{1,2}\s+(?:January|February|March|April|May|June|July|August|September|October|November|December))(?:\s+(?<revisedYear>\d{4}))?\s*</td>")]
	private static partial Regex ChangedCollectionDayRegex();

	/// <summary>
	/// Regex for the dates garden waste collections are suspended between, e.g. "suspended between Tuesday 22 December
	/// 2026 and Friday 1 January 2027".
	/// </summary>
	[GeneratedRegex(@"Garden waste collections[^<]*?suspended\s+between\s+[A-Za-z]+\s+(?<from>\d{1,2}\s+[A-Za-z]+\s+\d{4})\s+and\s+[A-Za-z]+\s+(?<until>\d{1,2}\s+[A-Za-z]+\s+\d{4})")]
	private static partial Regex GardenWasteSuspensionRegex();

	/// <summary>
	/// Regex for runs of whitespace, including non-breaking spaces.
	/// </summary>
	[GeneratedRegex(@"(?:\s|&nbsp;)+")]
	private static partial Regex WhitespaceRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting token
		if (clientSideResponse == null)
		{
			// Prepare client-side request
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://www.oxford.gov.uk/xfp/form/142",
				Method = "GET",
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting addresses
		else if (clientSideResponse.RequestId == 1)
		{
			// Get token from response
			var token = TokenRegex().Match(clientSideResponse.Content).Groups[1].Value;

			// Prepare client-side request
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{"__token", token},
				{"page", "12"},
				{"locale", "en_GB"},
				{"injectedParams", "{'formID': '142'}"},
				{"q6ad4e3bf432c83230a0347a6eea6c805c672efeb_0_0", postcode},
				{"callback", "{ 'action': 'ic', 'element': 'q6ad4e3bf432c83230a0347a6eea6c805c672efeb', 'data': 0, 'tableRow': -1 }"},
			});

			var requestHeaders = new Dictionary<string, string> {
				{"user-agent", Constants.UserAgent},
				{"content-type", Constants.FormUrlEncoded},
			};

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = "https://www.oxford.gov.uk/xfp/form/142",
				Method = "POST",
				Headers = requestHeaders,
				Body = requestBody,
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 2)
		{
			// Get addresses from response
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var uid = rawAddress.Groups["uid"].Value;

				// Exclude placeholder/invalid options
				if (uid == "-1" || uid == "111111")
				{
					continue;
				}

				var address = new Address
				{
					Property = rawAddress.Groups["address"].Value,
					Postcode = postcode,
					Uid = uid,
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
				NextClientSideRequest = clientSideRequest
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting token
		else if (clientSideResponse.RequestId == 1)
		{
			// The changes page is optional, so a failed request just means no changes are applied
			var christmasChanges = clientSideResponse.IsSuccessStatusCode
				? ParseChristmasChanges(clientSideResponse.Content)
				: new ChristmasChanges([], null);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = "https://www.oxford.gov.uk/xfp/form/142",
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
				NextClientSideRequest = clientSideRequest
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 2)
		{
			// Get token from response
			var token = TokenRegex().Match(clientSideResponse.Content).Groups[1].Value;

			// Prepare client-side request
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{"__token", token},
				{"page", "12"},
				{"locale", "en_GB"},
				{"q6ad4e3bf432c83230a0347a6eea6c805c672efeb_0_0", address.Postcode!},
				{"q6ad4e3bf432c83230a0347a6eea6c805c672efeb_1_0", address.Uid!},
				{"next", "Next"},
			});

			var requestHeaders = new Dictionary<string, string> {
				{"user-agent", Constants.UserAgent},
				{"content-type", Constants.FormUrlEncoded},
			};

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = "https://www.oxford.gov.uk/xfp/form/142",
				Method = "POST",
				Headers = requestHeaders,
				Body = requestBody,
				Options = new ClientSideOptions
				{
					Metadata = clientSideResponse.Options.Metadata,
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 3)
		{
			// Get bin days from response
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<(string Service, BinDay BinDay)>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var binType = rawBinDay.Groups["binType"].Value;
				var collectionDates = rawBinDay.Groups["collectionDates"].Value
					.Split(",")
					.Select(x => x.Trim())
					.Where(x => !string.IsNullOrWhiteSpace(x));

				// Skip if there are no collection dates (e.g. 'No Garden Collections at this Property')
				if (collectionDates.Any(x => x.StartsWith("No ")))
				{
					continue;
				}

				foreach (var collectionDate in collectionDates)
				{
					// Parse the date (e.g. 'Thursday 19 June 2025' or 'Thursday 04 Sep 2025')
					var date = DateOnly.ParseExact(
						collectionDate,
						["dddd dd MMMM yyyy", "dddd dd MMM yyyy"],
						CultureInfo.InvariantCulture,
						DateTimeStyles.None
					);

					// Get matching bin types from the type using the keys
					var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, binType);

					var binDay = new BinDay
					{
						Date = date,
						Address = address,
						Bins = matchedBinTypes,
					};

					binDays.Add((binType, binDay));
				}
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
	/// The dates garden waste collections are suspended between, inclusive.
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
	/// Parses the Christmas and New Year changes from the council's changes page.
	/// </summary>
	/// <remarks>
	/// The table's caption says which Christmas it is for, so without it nothing is parsed, and last year's table is
	/// never applied. A day without a year is in the caption's first year if it is in December, and the next year
	/// otherwise.
	/// </remarks>
	/// <param name="content">The changes page.</param>
	/// <returns>The changed collection days and the garden waste suspension.</returns>
	private static ChristmasChanges ParseChristmasChanges(string content)
	{
		content = WhitespaceRegex().Replace(content, " ");

		var yearMatch = ChristmasChangesYearRegex().Match(content);
		if (!yearMatch.Success)
		{
			return new ChristmasChanges([], null);
		}

		var startYear = int.Parse(yearMatch.Groups["year"].Value, CultureInfo.InvariantCulture);

		var changedCollectionDays = new List<ChangedCollectionDay>();
		foreach (Match rawChangedCollectionDay in ChangedCollectionDayRegex().Matches(content))
		{
			var normal = ParseTableDate(rawChangedCollectionDay.Groups["normal"].Value, rawChangedCollectionDay.Groups["normalYear"], startYear);
			var revised = ParseTableDate(rawChangedCollectionDay.Groups["revised"].Value, rawChangedCollectionDay.Groups["revisedYear"], startYear);

			changedCollectionDays.Add(new(normal, revised));
		}

		GardenWasteSuspension? gardenWasteSuspension = null;

		var suspensionMatch = GardenWasteSuspensionRegex().Match(content);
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
	/// Parses a date from the Christmas changes table, e.g. "25 December" or "1 January" with its year.
	/// </summary>
	/// <param name="dayAndMonth">The day and month, e.g. "25 December".</param>
	/// <param name="year">The year the council gives, if any.</param>
	/// <param name="startYear">The first year in the table's caption.</param>
	/// <returns>The date.</returns>
	private static DateOnly ParseTableDate(string dayAndMonth, Group year, int startYear)
	{
		if (year.Success)
		{
			return DateUtilities.ParseDateExact($"{dayAndMonth} {year.Value}", "d MMMM yyyy");
		}

		var date = DateUtilities.ParseDateExact($"{dayAndMonth} {startYear}", "d MMMM yyyy");

		return date.Month == 12 ? date : date.AddYears(1);
	}

	/// <summary>
	/// Applies the Christmas and New Year changes carried in the metadata to the bin days.
	/// </summary>
	/// <remarks>
	/// Changes are only published on the council's website, so garden waste due while collections are suspended is
	/// removed, and each other collection on a normal day is moved to its revised day. Each service is normally collected
	/// on the same weekday, so a service listed on more than one weekday means the lookup already has the revised days,
	/// and they are left as listed.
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

		return [.. binDays.Select(binDay => changedCollectionDays.TryGetValue(binDay.BinDay.Date, out var revised)
			? (binDay.Service, new BinDay { Date = revised, Address = address, Bins = binDay.BinDay.Bins })
			: binDay)];
	}

	/// <summary>
	/// Creates the notice describing the council's Christmas and New Year changes.
	/// </summary>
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
