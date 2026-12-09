namespace BinDays.Api.Collectors.Collectors.Vendors;

using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Base collector implementation for councils using the Placecube digital place platform.
/// </summary>
internal abstract partial class PlacecubeCollectorBase : GovUkCollectorBase
{
	/// <summary>
	/// The base URL of the council's website (no trailing slash).
	/// </summary>
	protected abstract string BaseUrl { get; }

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	protected abstract IReadOnlyCollection<Bin> BinTypes { get; }

	/// <summary>
	/// The council's page of Christmas collection changes.
	/// </summary>
	private string ChristmasChangesUrl => $"{BaseUrl}/w/christmas-waste-collections";

	/// <summary>
	/// Regex for the period refuse, paper and card, recycling, and food waste collections are on an amended schedule,
	/// e.g. "From Friday 25 December 2026 to Saturday 16 January 2027, refuse, paper and card, recycling, and food
	/// waste collections, will be on an amended schedule".
	/// </summary>
	[GeneratedRegex(@"From [A-Za-z]+ (?<from>\d{1,2} [A-Za-z]+ \d{4}) to [A-Za-z]+ (?<until>\d{1,2} [A-Za-z]+ \d{4}), refuse[^.]*? will be on an amended schedule")]
	private static partial Regex AmendedScheduleRegex();

	/// <summary>
	/// Regex for a moved garden waste collection, e.g. "The collection that would have taken place on Friday 25
	/// December 2026 will take place on Tuesday 29 December 2026 instead".
	/// </summary>
	[GeneratedRegex(@"collection that would have taken place on [A-Za-z]+ (?<from>\d{1,2} [A-Za-z]+ \d{4}) will take place on [A-Za-z]+ (?<to>\d{1,2} [A-Za-z]+ \d{4}) instead")]
	private static partial Regex GardenWasteMoveRegex();

	/// <summary>
	/// Regex for the period with no scheduled garden waste collections, e.g. "From Monday 28 December 2026 to Sunday 10
	/// January 2027, there will be no scheduled garden waste collections".
	/// </summary>
	[GeneratedRegex(@"From [A-Za-z]+ (?<from>\d{1,2} [A-Za-z]+ \d{4}) to [A-Za-z]+ (?<until>\d{1,2} [A-Za-z]+ \d{4}), there will be no scheduled garden waste collections")]
	private static partial Regex GardenWastePauseRegex();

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

	/// <summary>
	/// Regex to extract the Liferay CSRF auth token.
	/// </summary>
	[GeneratedRegex(@"Liferay\.authToken\s*=\s*'(?<token>[^']+)'")]
	private static partial Regex TokenRegex();

	/// <summary>
	/// Regex to extract the Liferay form date required for portlet POST validations.
	/// </summary>
	[GeneratedRegex(@"id=""[^""]*formDate""[^>]*value=""(?<formDate>\d+)""")]
	private static partial Regex FormDateRegex();

	/// <summary>
	/// Regex to extract the Liferay company ID.
	/// </summary>
	[GeneratedRegex(@"getCompanyId:\s*function\(\)\s*\{\s*return\s*'(?<companyId>\d+)';\s*\}")]
	private static partial Regex CompanyIdRegex();

	/// <summary>
	/// Regex to extract bin days from the resulting HTML table.
	/// </summary>
	[GeneratedRegex(@"<td>(?<service>[^<]+)<\/td>\s*<td>\s*(?<date>[a-zA-Z]+\s+\d+\s+[a-zA-Z]+\s+\d+)\s*<\/td>")]
	private static partial Regex BinDaysRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare initial client-side request to load Liferay tokens and session cookies
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{BaseUrl}/check-your-collection-day",
				Method = "GET",
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Process initial page, extract security tokens, and request addresses
		else if (clientSideResponse.RequestId == 1)
		{
			var token = TokenRegex().Match(clientSideResponse.Content).Groups["token"].Value;
			var companyId = CompanyIdRegex().Match(clientSideResponse.Content).Groups["companyId"].Value;

			var setCookieHeader = clientSideResponse.Headers["set-cookie"];
			var cookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader);

			var requestBody = $$"""
			{
				"/placecube_digitalplace.addresscontext/search-address-by-postcode": {
					"companyId": "{{companyId}}",
					"postcode": "{{postcode}}",
					"fallbackToNationalLookup": false
				}
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{BaseUrl}/api/jsonws/invoke",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "accept", "*/*" },
					{ "accept-language", "en-GB,en;q=0.9" },
					{ "origin", BaseUrl },
					{ "referer", $"{BaseUrl}/check-your-collection-day" },
					{ "x-csrf-token", token },
					{ "content-type", Constants.ApplicationJson },
					{ "cookie", cookies },
					{ "sec-fetch-dest", "empty" },
					{ "sec-fetch-mode", "cors" },
					{ "sec-fetch-site", "same-origin" },
				},
				Body = requestBody,
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Parse JSON response into addresses
		else if (clientSideResponse.RequestId == 2)
		{
			using var doc = JsonDocument.Parse(clientSideResponse.Content);
			var root = doc.RootElement;

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var element in root.EnumerateArray())
			{
				var uprn = element.GetProperty("UPRN").GetString()!;
				var fullAddress = element.GetProperty("fullAddress").GetString()!;

				var address = new Address
				{
					Property = fullAddress,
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
		// Prepare client-side request for getting the Christmas collection changes
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = ChristmasChangesUrl,
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request to load Liferay tokens and session cookies
		else if (clientSideResponse.RequestId == 1)
		{
			// The changes page is optional, so a failed request just means no changes are applied
			var christmasChanges = clientSideResponse.IsSuccessStatusCode
				? ParseChristmasChanges(clientSideResponse.Content)
				: new ChristmasChanges(null, null, null);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{BaseUrl}/check-your-collection-day",
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "gardenWasteMove", christmasChanges.GardenWasteMove is { } move ? $"{move.From:yyyy-MM-dd}>{move.To:yyyy-MM-dd}" : string.Empty },
						{ "gardenWastePause", christmasChanges.GardenWastePause is { } pause ? $"{pause.From:yyyy-MM-dd}>{pause.To:yyyy-MM-dd}" : string.Empty },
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
		// Process initial page, format multipart body, and post to Liferay portlet
		else if (clientSideResponse.RequestId == 2)
		{
			var token = TokenRegex().Match(clientSideResponse.Content).Groups["token"].Value;
			var formDate = FormDateRegex().Match(clientSideResponse.Content).Groups["formDate"].Value;

			var setCookieHeader = clientSideResponse.Headers["set-cookie"];
			var cookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader);

			var uprn = address.Uid!;
			var fullAddress = address.Property!;

			var boundary = "----WebKitFormBoundary7MA4YWxkTrZu0gW";
			var portletPrefix = "_com_placecube_digitalplace_local_waste_portlet_CollectionDayFinderPortlet_";

			var requestBody = ProcessingUtilities.BuildMultipartFormData(boundary, new()
			{
				{ $"{portletPrefix}formDate", formDate },
				{ $"{portletPrefix}postcode", address.Postcode! },
				{ $"{portletPrefix}uprn", uprn },
				{ $"{portletPrefix}fullAddress", fullAddress },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = $"{BaseUrl}/check-your-collection-day?p_p_id=com_placecube_digitalplace_local_waste_portlet_CollectionDayFinderPortlet&p_p_lifecycle=0&p_p_state=normal&p_p_mode=view&_com_placecube_digitalplace_local_waste_portlet_CollectionDayFinderPortlet_mvcRenderCommandName=%2Fcollection_day_finder%2Fget_days",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "accept", "*/*" },
					{ "accept-language", "en-GB,en;q=0.9" },
					{ "origin", BaseUrl },
					{ "referer", $"{BaseUrl}/check-your-collection-day" },
					{ "x-csrf-token", token },
					{ "x-pjax", "true" },
					{ "x-requested-with", Constants.XmlHttpRequest },
					{ "content-type", $"multipart/form-data; boundary={boundary}" },
					{ "cookie", cookies },
					{ "sec-fetch-dest", "empty" },
					{ "sec-fetch-mode", "cors" },
					{ "sec-fetch-site", "same-origin" },
				},
				Body = requestBody,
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
		// Parse resulting HTML portlet output to extract bin days
		else if (clientSideResponse.RequestId == 3)
		{
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value.Trim();
				var dateString = rawBinDay.Groups["date"].Value.Trim();

				var date = DateUtilities.ParseDateExact(dateString, "dddd dd MMM yyyy");

				var matchedBins = ProcessingUtilities.GetMatchingBins(BinTypes, service);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = matchedBins,
				};

				binDays.Add(binDay);
			}

			binDays = ApplyGardenWasteChanges(binDays, address, clientSideResponse.Options.Metadata);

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
	/// A pair of dates from the council's Christmas changes, e.g. a period, or a collection's old and new dates.
	/// </summary>
	/// <param name="From">The first date of the period, or the old date.</param>
	/// <param name="To">The last date of the period, inclusive, or the new date.</param>
	private sealed record DatePair(DateOnly From, DateOnly To);

	/// <summary>
	/// The council's Christmas collection changes.
	/// </summary>
	/// <param name="AmendedSchedule">The period refuse, paper and card, recycling, and food waste are on an amended schedule, or null.</param>
	/// <param name="GardenWasteMove">The moved garden waste collection, or null.</param>
	/// <param name="GardenWastePause">The period with no scheduled garden waste collections, or null.</param>
	private sealed record ChristmasChanges(DatePair? AmendedSchedule, DatePair? GardenWasteMove, DatePair? GardenWastePause);

	/// <summary>
	/// Parses the council's Christmas collection changes.
	/// </summary>
	/// <remarks>
	/// The council's dates have years, so last year's changes are never applied.
	/// </remarks>
	/// <param name="content">The Christmas changes page.</param>
	/// <returns>The changes the page states.</returns>
	private static ChristmasChanges ParseChristmasChanges(string content)
	{
		var text = WhitespaceRegex().Replace(HtmlTagRegex().Replace(content, " "), " ");

		return new ChristmasChanges(
			ParseDatePair(AmendedScheduleRegex().Match(text), "until"),
			ParseDatePair(GardenWasteMoveRegex().Match(text), "to"),
			ParseDatePair(GardenWastePauseRegex().Match(text), "until")
		);
	}

	/// <summary>
	/// Parses the "from" date and a second date from a match, e.g. "25 December 2026".
	/// </summary>
	/// <param name="match">The match.</param>
	/// <param name="toGroup">The name of the group with the second date.</param>
	/// <returns>The dates, or null if the match failed.</returns>
	private static DatePair? ParseDatePair(Match match, string toGroup)
	{
		if (!match.Success)
		{
			return null;
		}

		return new DatePair(
			DateUtilities.ParseDateExact(match.Groups["from"].Value, "d MMMM yyyy"),
			DateUtilities.ParseDateExact(match.Groups[toGroup].Value, "d MMMM yyyy")
		);
	}

	/// <summary>
	/// Applies the garden waste changes carried in the metadata to the bin days.
	/// </summary>
	/// <remarks>
	/// The lookup already shows the amended schedule for other collections, but not the garden waste changes. The
	/// moved garden waste collection is moved to its new date, and other garden waste collections while they are
	/// paused are removed. The moved collection is kept even when its new date is in the pause, as the council states
	/// it, but only for addresses whose garden waste is collected on the weekday of its old date, so another round's
	/// usual collection on the new date is still removed.
	/// </remarks>
	/// <param name="binDays">The bin days.</param>
	/// <param name="address">The address.</param>
	/// <param name="metadata">The metadata carrying the changes.</param>
	/// <returns>The bin days with the garden waste changes applied.</returns>
	private static List<BinDay> ApplyGardenWasteChanges(List<BinDay> binDays, Address address, Dictionary<string, string> metadata)
	{
		var move = ParseMetadataDatePair(metadata["gardenWasteMove"]);
		var pause = ParseMetadataDatePair(metadata["gardenWastePause"]);

		if (move != null)
		{
			binDays = [.. binDays.Select(binDay => IsGardenWaste(binDay) && binDay.Date == move.From
				? new BinDay { Date = move.To, Address = address, Bins = binDay.Bins }
				: binDay)];
		}

		if (pause == null)
		{
			return binDays;
		}

		var gardenWasteWeekday = binDays
			.Where(binDay => IsGardenWaste(binDay) && (binDay.Date < pause.From || binDay.Date > pause.To))
			.GroupBy(binDay => binDay.Date.DayOfWeek)
			.OrderByDescending(weekday => weekday.Count())
			.Select(weekday => (DayOfWeek?)weekday.Key)
			.FirstOrDefault();

		var isMovedRound = move != null && gardenWasteWeekday == move.From.DayOfWeek;

		return [.. binDays.Where(binDay => !IsGardenWaste(binDay)
			|| binDay.Date < pause.From
			|| binDay.Date > pause.To
			|| (isMovedRound && binDay.Date == move!.To))];
	}

	/// <summary>
	/// Gets whether a bin day is a garden waste collection.
	/// </summary>
	/// <param name="binDay">The bin day.</param>
	/// <returns>Whether the bin day is a garden waste collection.</returns>
	private static bool IsGardenWaste(BinDay binDay) => binDay.Bins.Any(bin => bin.Name == "Garden Waste");

	/// <summary>
	/// Parses a pair of dates carried in the metadata, e.g. "2026-12-28>2027-01-10".
	/// </summary>
	/// <param name="value">The metadata value.</param>
	/// <returns>The dates, or null if the value is empty.</returns>
	private static DatePair? ParseMetadataDatePair(string value)
	{
		if (value.Length == 0)
		{
			return null;
		}

		var parts = value.Split('>', 2);

		return new DatePair(
			DateUtilities.ParseDateExact(parts[0], "yyyy-MM-dd"),
			DateUtilities.ParseDateExact(parts[1], "yyyy-MM-dd")
		);
	}

	/// <summary>
	/// Creates the notice of the council's Christmas collection changes.
	/// </summary>
	/// <remarks>
	/// The council publishes the amended schedule for refuse, paper and card, recycling, and food waste as a document,
	/// which the app can't open, so the notice gives the changes in its own words, and says the dates shown already
	/// include them.
	/// </remarks>
	/// <param name="christmasChanges">The Christmas changes.</param>
	/// <returns>The notice, or null if there are no changes.</returns>
	private Notice? CreateNotice(ChristmasChanges christmasChanges)
	{
		var paragraphs = new List<string>();
		var dates = new List<DateOnly>();

		if (christmasChanges.AmendedSchedule is { } amendedSchedule)
		{
			paragraphs.Add(string.Create(CultureInfo.InvariantCulture, $"Refuse, paper and card, recycling, and food waste collections are on an amended schedule from {amendedSchedule.From:dddd d MMMM} to {amendedSchedule.To:dddd d MMMM}."));
			dates.Add(amendedSchedule.To);
		}

		if (christmasChanges.GardenWasteMove is { } move)
		{
			paragraphs.Add(string.Create(CultureInfo.InvariantCulture, $"The garden waste collection due on {move.From:dddd d MMMM} will take place on {move.To:dddd d MMMM} instead."));
			dates.Add(move.To);
		}

		if (christmasChanges.GardenWastePause is { } pause)
		{
			paragraphs.Add(string.Create(CultureInfo.InvariantCulture, $"There are no other garden waste collections from {pause.From:dddd d MMMM} to {pause.To:dddd d MMMM}."));
			dates.Add(pause.To);
		}

		if (paragraphs.Count == 0)
		{
			return null;
		}

		paragraphs.Add("The dates shown already include these changes.");

		return NoticeUtilities.CreateNotice(
			string.Concat(paragraphs.Select(paragraph => $"<p>{paragraph}</p>")),
			new(ChristmasChangesUrl),
			dates.Max()
		);
	}
}
