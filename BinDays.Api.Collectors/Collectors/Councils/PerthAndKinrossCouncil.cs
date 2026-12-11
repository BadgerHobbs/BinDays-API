namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Perth and Kinross Council.
/// </summary>
internal sealed partial class PerthAndKinrossCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Perth and Kinross Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.pkc.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "perth-and-kinross";

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.HandledByCollector;

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "Non-Recyclable General Waste",
			Colour = BinColour.Green,
			Keys = [ "Green-lidded" ],
		},
		new()
		{
			Name = "Paper and Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue-lidded" ],
		},
		new()
		{
			Name = "Plastic, Soft Plastics, Cans, Cartons and Foil Recycling",
			Colour = BinColour.Grey,
			Keys = [ "Grey-lidded" ],
		},
		new()
		{
			Name = "Food and Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Brown-lidded" ],
		},
	];

	/// <summary>
	/// The base URL for the Perth and Kinross AchieveService API.
	/// </summary>
	private const string _baseUrl = "https://pkc-self.achieveservice.com";

	/// <summary>
	/// The session initialization URL for the AchieveService form.
	/// </summary>
	private const string _sessionUrl = $"{_baseUrl}/en/AchieveForms/?form_uri=sandbox-publish://AF-Process-de9223b1-a7c6-408f-aaa3-aee33fd7f7fa/AF-Stage-9fa33e2e-4c1b-4963-babf-4348ab8154bc/definition.json&consentMessage=yes";

	/// <summary>
	/// Regex to extract the session ID from the form page content.
	/// </summary>
	[GeneratedRegex(@"sid=(?<sid>[a-f0-9]+)")]
	private static partial Regex SessionIdRegex();

	/// <summary>
	/// The council's page of festive collection changes.
	/// </summary>
	private const string _festiveCollectionsUrl = "https://www.pkc.gov.uk/festive-collections";

	/// <summary>
	/// Regex to extract date and type entries from the DatesForCalendarCreation field.
	/// </summary>
	[GeneratedRegex(@"\{ date: '(?<date>[^']+)', type: '(?<type>[^']+)'\}")]
	private static partial Regex CalendarDateRegex();

	/// <summary>
	/// Regex for the festive collection changes: the page heading, and the changes from the alert box up to the
	/// general advice that follows them.
	/// </summary>
	[GeneratedRegex(@"<h1[^>]*>(?<heading>[^<]+)</h1>.*?(?<changes><div class=""alert alert--info"".*?)(?=<p>Please note|<h2)", RegexOptions.Singleline)]
	private static partial Regex FestiveNoticeRegex();

	/// <summary>
	/// Regex for the date the festive collections page was last modified.
	/// </summary>
	[GeneratedRegex(@"Last modified on (?<date>\d{1,2} (?:January|February|March|April|May|June|July|August|September|October|November|December) \d{4})")]
	private static partial Regex LastModifiedRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for starting the session
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _sessionUrl,
				Method = "GET",
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting addresses
		else if (clientSideResponse.RequestId == 1)
		{
			var setCookieHeader = clientSideResponse.Headers["set-cookie"];
			var cookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader);
			var sessionId = SessionIdRegex().Match(clientSideResponse.Content).Groups["sid"].Value;

			var requestBody = $$"""
			{
				"formValues": {
					"Bin collections": {
						"postcode_search": {
							"value": "{{postcode}}"
						}
					}
				}
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{_baseUrl}/apibroker/runLookup?id=5876a68c6c9f0&sid={sessionId}",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.ApplicationJson },
					{ "cookie", cookies },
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
			using var jsonDocument = JsonDocument.Parse(clientSideResponse.Content);
			var rowsData = jsonDocument.RootElement
				.GetProperty("integration")
				.GetProperty("transformed")
				.GetProperty("rows_data");

			// No matching addresses are returned as an empty array rather than an object
			if (rowsData.ValueKind == JsonValueKind.Array)
			{
				return new GetAddressesResponse { Addresses = [] };
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var row in rowsData.EnumerateObject())
			{
				var rowData = row.Value;

				var address = new Address
				{
					Property = rowData.GetProperty("display").GetString()!.Trim(),
					Postcode = postcode,
					Uid = rowData.GetProperty("uprn").GetString()!.Trim(),
				};

				addresses.Add(address);
			}

			var getAddressesResponse = new GetAddressesResponse
			{
				Addresses = [.. addresses],
			};

			return getAddressesResponse;
		}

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
				Url = _festiveCollectionsUrl,
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for starting the session
		else if (clientSideResponse.RequestId == 1)
		{
			// The changes are published by area, which the lookup doesn't give, so they are shown as a notice rather
			// than applied. The page is optional, so a failed request just means no notice.
			var notice = clientSideResponse.IsSuccessStatusCode ? ParseFestiveNotice(clientSideResponse.Content) : null;

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _sessionUrl,
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ NoticeUtilities.MetadataKey, NoticeUtilities.ToMetadataValue(notice) },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 2)
		{
			var setCookieHeader = clientSideResponse.Headers["set-cookie"];
			var cookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader);
			var sessionId = SessionIdRegex().Match(clientSideResponse.Content).Groups["sid"].Value;
			var uid = address.Uid!;

			var requestBody = $$"""
			{
				"formValues": {
					"Bin collections": {
						"propertyUPRNQuery": {
							"value": "{{uid}}"
						}
					}
				}
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = $"{_baseUrl}/apibroker/runLookup?id=673dc0e5e5bd0&sid={sessionId}",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.ApplicationJson },
					{ "cookie", cookies },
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
		// Process bin days from response
		else if (clientSideResponse.RequestId == 3)
		{
			using var jsonDocument = JsonDocument.Parse(clientSideResponse.Content);
			var rowsData = jsonDocument.RootElement
				.GetProperty("integration")
				.GetProperty("transformed")
				.GetProperty("rows_data");

			// An address without a collection schedule is returned as an empty array rather than an object
			if (rowsData.ValueKind == JsonValueKind.Array)
			{
				return new GetBinDaysResponse { BinDays = [] };
			}

			var datesString = rowsData
				.GetProperty("0")
				.GetProperty("DatesForCalendarCreation")
				.GetString()!;

			// Iterate through each calendar entry, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match match in CalendarDateRegex().Matches(datesString)!)
			{
				var dateString = match.Groups["date"].Value;
				var typeString = match.Groups["type"].Value;

				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, typeString);
				if (matchedBins.Count == 0)
				{
					continue;
				}

				binDays.Add(new BinDay
				{
					Date = DateUtilities.ParseDateExact(dateString, "yyyy-MM-dd"),
					Address = address,
					Bins = matchedBins,
				});
			}

			var notice = NoticeUtilities.GetFromMetadata(clientSideResponse);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays),
				Notices = notice != null ? [notice] : null,
			};

			return getBinDaysResponse;
		}

		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// Parses the festive collection changes as a notice, if the page has them.
	/// </summary>
	/// <remarks>
	/// The changes give days without a year, so the Christmas they are for comes from when the page was last
	/// modified: from October to January it is that Christmas. Outside those months the page could be last year's,
	/// so no notice is returned.
	/// </remarks>
	/// <param name="content">The festive collections page.</param>
	/// <returns>The notice, or null if the page has no changes or wasn't modified around Christmas.</returns>
	private static Notice? ParseFestiveNotice(string content)
	{
		var noticeMatch = FestiveNoticeRegex().Match(content);
		var lastModifiedMatch = LastModifiedRegex().Match(content);

		if (!noticeMatch.Success || !lastModifiedMatch.Success)
		{
			return null;
		}

		var lastModified = DateUtilities.ParseDateExact(lastModifiedMatch.Groups["date"].Value, "d MMMM yyyy");

		int christmasYear;
		if (lastModified.Month >= 10)
		{
			christmasYear = lastModified.Year;
		}
		else if (lastModified.Month == 1)
		{
			christmasYear = lastModified.Year - 1;
		}
		else
		{
			return null;
		}

		var html = $"<p>{noticeMatch.Groups["heading"].Value}</p>{noticeMatch.Groups["changes"].Value}";

		return NoticeUtilities.CreateNotice(html, new(_festiveCollectionsUrl), new DateOnly(christmasYear + 1, 1, 31));
	}
}
