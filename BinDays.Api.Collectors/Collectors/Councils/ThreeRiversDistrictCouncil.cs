namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

/// <summary>
/// Collector implementation for Three Rivers District Council.
/// </summary>
internal sealed class ThreeRiversDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Three Rivers District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.threerivers.gov.uk/services/waste-and-recycling/find-my-bin-collection-day");

	/// <inheritdoc/>
	public override string GovUkId => "three-rivers";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Green,
			Keys = [ "0 REFUSE" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Any,
			Keys = [ "BAG REFUSE" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Black,
			Keys = [ "RECYCLING" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = new("Silver", "#C0C0C0"),
			Keys = [ "FOOD POD" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Food Waste (Communal)",
			Colour = BinColour.Any,
			Keys = [ "0 FOOD" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "GARDEN WASTE" ],
		},
	];

	/// <summary>
	/// The base URL of the council's AchieveForms site.
	/// </summary>
	private const string _baseUrl = "https://my.threerivers.gov.uk";

	/// <summary>
	/// The URL of the council's collection calendar form, which shows a link to the council's privacy notice before the form itself.
	/// </summary>
	private const string _sessionUrl = $"{_baseUrl}/en/AchieveForms/?form_uri=sandbox-publish://AF-Process-52df96e3-992a-4b39-bba3-06cfaabcb42b/AF-Stage-01ee28aa-1584-442c-8d1f-119b6e27114a/definition.json&noLoginPrompt=1";

	/// <summary>
	/// The URL of the council's Achieve Forms lookups.
	/// </summary>
	private const string _lookupUrl = $"{_baseUrl}/apibroker/runLookup";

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
		// Prepare client-side request for continuing past the privacy notice link to the form
		else if (clientSideResponse.RequestId == 1)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateFormRequest(clientSideResponse),
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting the lookup token
		else if (clientSideResponse.RequestId == 2)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = AchieveFormsUtilities.CreateLookupTokenRequest(_baseUrl, clientSideResponse, requestId: 3),
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting addresses
		else if (clientSideResponse.RequestId == 3)
		{
			var (cookies, lookupToken) = AchieveFormsUtilities.GetLookupSession(clientSideResponse);

			var requestBody = $$"""
			{
				"formValues": {
					"Section 1": {
						"postcode_search": { "value": "{{postcode}}" }
					}
				}
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 4,
				Url = $"{_lookupUrl}?id=569502c503341&lookupContextToken={lookupToken}",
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
		else if (clientSideResponse.RequestId == 4)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var rawAddresses = jsonDoc.RootElement
				.GetProperty("integration")
				.GetProperty("transformed")
				.GetProperty("select_data");

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in rawAddresses.EnumerateArray())
			{
				var address = new Address
				{
					Property = rawAddress.GetProperty("label").GetString()!,
					Postcode = postcode,
					Uid = rawAddress.GetProperty("value").GetString()!,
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
		// Prepare client-side request for starting the session
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _sessionUrl,
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for continuing past the privacy notice link to the form
		else if (clientSideResponse.RequestId == 1)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateFormRequest(clientSideResponse),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the lookup token
		else if (clientSideResponse.RequestId == 2)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = AchieveFormsUtilities.CreateLookupTokenRequest(_baseUrl, clientSideResponse, requestId: 3),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the Bartec token required by the collection lookup
		else if (clientSideResponse.RequestId == 3)
		{
			var (cookies, lookupToken) = AchieveFormsUtilities.GetLookupSession(clientSideResponse);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 4,
				Url = $"{_lookupUrl}?id=58986058d4be0&lookupContextToken={lookupToken}",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.ApplicationJson },
					{ "cookie", cookies },
				},
				Body = """{ "formValues": {} }""",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "cookie", cookies },
						{ "lookupToken", lookupToken },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the collection dates
		else if (clientSideResponse.RequestId == 4)
		{
			var cookies = clientSideResponse.Options.Metadata["cookie"];
			var lookupToken = clientSideResponse.Options.Metadata["lookupToken"];

			using var tokenDoc = JsonDocument.Parse(clientSideResponse.Content);
			var token = tokenDoc.RootElement
				.GetProperty("integration")
				.GetProperty("transformed")
				.GetProperty("rows_data")
				.GetProperty("0")
				.GetProperty("token")
				.GetString()!;

			// The council website requests the dates for the next two weeks, so ask for eight weeks to show more
			var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Europe/London"));
			var minDate = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
			var maxDate = today.AddDays(56).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

			var requestBody = $$"""
			{
				"formValues": {
					"Section 1": {
						"UPRN": { "value": "{{address.Uid}}" },
						"token": { "value": "{{token}}" },
						"todaysdate": { "value": "{{minDate}}T00:00:00" },
						"twoweeks": { "value": "{{maxDate}}T00:00:00" }
					}
				}
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 5,
				Url = $"{_lookupUrl}?id=58ac332f9e831&lookupContextToken={lookupToken}",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.ApplicationJson },
					{ "cookie", cookies },
				},
				Body = requestBody,
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 5)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var rawBinDays = jsonDoc.RootElement
				.GetProperty("integration")
				.GetProperty("transformed")
				.GetProperty("rows_data");

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();

			// Properties without collections return an empty array rather than an object of rows
			if (rawBinDays.ValueKind == JsonValueKind.Object)
			{
				foreach (var rawBinDay in rawBinDays.EnumerateObject())
				{
					var date = DateUtilities.ParseDateExact(
						rawBinDay.Value.GetProperty("Date").GetString()!,
						"dd-MM-yyyy"
					);

					var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, rawBinDay.Value.GetProperty("JobName").GetString()!);

					var binDay = new BinDay
					{
						Date = date,
						Address = address,
						Bins = matchedBinTypes,
					};

					binDays.Add(binDay);
				}
			}

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays),
			};

			return getBinDaysResponse;
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// Creates the client-side request for the form, using the session from the page linking to the privacy notice.
	/// </summary>
	private static ClientSideRequest CreateFormRequest(ClientSideResponse clientSideResponse)
	{
		var cookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]);

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = 2,
			Url = $"{_sessionUrl}&accept=yes",
			Method = "GET",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "cookie", cookies },
			},
		};

		return clientSideRequest;
	}
}
