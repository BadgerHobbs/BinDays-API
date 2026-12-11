namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for The Highland Council.
/// </summary>
internal sealed partial class TheHighlandCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "The Highland Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.highland.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "highland";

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
			Keys = [ "refuseNextDateNew" ],
		},
		new()
		{
			Name = "Paper, Card and Cardboard Recycling",
			Colour = BinColour.Blue,
			Keys = [ "fibresNextDateNew" ],
		},
		new()
		{
			Name = "Plastics, Metals and Cartons Recycling",
			Colour = BinColour.Green,
			Keys = [ "containersNextDateNew" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "foodNextDateNew" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "gardenNextDateNew" ],
		},
	];

	/// <summary>
	/// The base URL for The Highland Council Self service.
	/// </summary>
	private const string _baseUrl = "https://self.highland.gov.uk";

	/// <summary>
	/// The council's page of festive collection changes.
	/// </summary>
	private const string _festiveChangesUrl = "https://www.highland.gov.uk/festivebindays";

	/// <summary>
	/// Regex for the household waste collections section of the festive changes page, up to the next heading.
	/// </summary>
	[GeneratedRegex(@"<h3>(?<heading>Household waste collections)</h3>(?<content>.*?)(?=<h[1-3])", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
	private static partial Regex HouseholdWasteSectionRegex();

	/// <summary>
	/// Regex for the dates with a year in the household waste collections section, e.g. "1 January 2027".
	/// </summary>
	[GeneratedRegex(@"\b\d{1,2} (?:January|February|March|April|May|June|July|August|September|October|November|December) \d{4}\b")]
	private static partial Regex DateWithYearRegex();

	/// <summary>
	/// Regex for runs of whitespace, including non-breaking spaces.
	/// </summary>
	[GeneratedRegex(@"(?:\s|&nbsp;)+")]
	private static partial Regex WhitespaceRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for starting the session
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/service/Check_your_household_bin_collection_days",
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
			var setCookieHeader = clientSideResponse.Headers["set-cookie"];
			var cookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader);

			var requestBody = $$"""
			{
				"formValues": {
					"Section 2": {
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
				Url = $"{_baseUrl}/apibroker/runLookup?id=5af1c13a31337",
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
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var rowsData = jsonDoc.RootElement
				.GetProperty("integration")
				.GetProperty("transformed")
				.GetProperty("rows_data");

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var row in rowsData.EnumerateObject())
			{
				var rowData = row.Value;

				var address = new Address
				{
					Property = rowData.GetProperty("display").GetString()!,
					Postcode = postcode,
					Uid = rowData.GetProperty("name").GetString()!,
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
				Url = _festiveChangesUrl,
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
			// The changes page is optional, so a failed request just means no notice
			var notice = clientSideResponse.IsSuccessStatusCode ? CreateNotice(clientSideResponse.Content) : null;

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{_baseUrl}/service/Check_your_household_bin_collection_days",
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
		// Prepare client-side request for bin day lookup
		else if (clientSideResponse.RequestId == 2)
		{
			var setCookieHeader = clientSideResponse.Headers["set-cookie"];
			var cookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader);

			var requestBody = $$"""
			{
				"formValues": {
					"Section 2": {
						"propertyuprn": {
							"value": "{{address.Uid!}}"
						}
					}
				}
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = $"{_baseUrl}/apibroker/runLookup?id=660d44a698632",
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
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var rowsData = jsonDoc.RootElement
				.GetProperty("integration")
				.GetProperty("transformed")
				.GetProperty("rows_data");

			// Iterate through each row, and create new bin day objects
			var binDays = new List<BinDay>();
			foreach (var row in rowsData.EnumerateObject())
			{
				var rowData = row.Value;

				// Iterate through each service date, and create a new bin day object
				foreach (var service in new[]
				{
					"refuseNextDateNew",
					"fibresNextDateNew",
					"containersNextDateNew",
					"foodNextDateNew",
					"gardenNextDateNew",
				})
				{
					var collectionDate = rowData.GetProperty(service).GetString()!;
					if (string.IsNullOrWhiteSpace(collectionDate))
					{
						continue;
					}

					var bins = ProcessingUtilities.GetMatchingBins(_binTypes, service);
					var binDay = new BinDay
					{
						Date = DateUtilities.ParseDateExact(collectionDate, "yyyy-MM-dd"),
						Address = address,
						Bins = bins,
					};

					binDays.Add(binDay);
				}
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
	/// Creates the notice of the council's festive household waste collection changes.
	/// </summary>
	/// <remarks>
	/// The council says when collections due on public holidays will be collected instead, but not on which day, so
	/// the dates shown aren't changed. The notice runs until the latest date the section gives with a year, and without
	/// one there is no notice, so last year's notice is never shown.
	/// </remarks>
	/// <param name="content">The festive changes page.</param>
	/// <returns>The notice, or null if the page has no household waste changes.</returns>
	private static Notice? CreateNotice(string content)
	{
		var match = HouseholdWasteSectionRegex().Match(WhitespaceRegex().Replace(content, " "));
		if (!match.Success)
		{
			return null;
		}

		var dates = DateWithYearRegex().Matches(match.Groups["content"].Value)
			.Select(date => DateUtilities.ParseDateExact(date.Value, "d MMMM yyyy"))
			.ToList();

		if (dates.Count == 0)
		{
			return null;
		}

		var html = $"<p>{match.Groups["heading"].Value}</p>{match.Groups["content"].Value}";

		return NoticeUtilities.CreateNotice(html, new(_festiveChangesUrl), dates.Max());
	}
}
