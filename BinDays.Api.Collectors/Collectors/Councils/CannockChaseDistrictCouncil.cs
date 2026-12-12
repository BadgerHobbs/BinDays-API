namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Cannock Chase District Council.
/// </summary>
internal sealed partial class CannockChaseDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Cannock Chase District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.cannockchasedc.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "cannock-chase";

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// Keys are the bin colours used by the council's collection date lists. Dates shared by two bins
	/// are listed under combined keys (e.g. <c>green_brown</c>), which match both bins.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Green,
			Keys = [ "green" ],
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Blue,
			Keys = [ "blue" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "brown" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "grey" ],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// The base URL of the council's customer portal.
	/// </summary>
	private const string _baseUrl = "https://customers.cannockchasedc.gov.uk";

	/// <summary>
	/// The form's session variables, marking an address as selected.
	/// Base64 of <c>{"ADDRESSSELECTED":{"value":true,"scope":"SERVERCLIENTWITHUPDATE"}}</c>.
	/// </summary>
	private const string _addressSelectedVariables = "eyJBRERSRVNTU0VMRUNURUQiOnsidmFsdWUiOnRydWUsInNjb3BlIjoiU0VSVkVSQ0xJRU5UV0lUSFVQREFURSJ9fQ==";

	/// <summary>
	/// Regex to parse JSONP responses.
	/// </summary>
	[GeneratedRegex(@"^[^(]+\((?<json>.*)\)$", RegexOptions.Singleline)]
	private static partial Regex JsonpRegex();

	/// <summary>
	/// Regex to capture hidden form fields.
	/// </summary>
	[GeneratedRegex(@"name=""(?<name>ABOUTMYAREA_[^""]+)"" value=""(?<value>[^""]*)""")]
	private static partial Regex HiddenFieldRegex();

	/// <summary>
	/// Regex for the form's base64 serialized variables, which hold the collection dates.
	/// </summary>
	[GeneratedRegex(@"ABOUTMYAREASerializedVariables\s*=\s*""(?<variables>[^""]+)""")]
	private static partial Regex SerializedVariablesRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var jsonPayload = $$$"""
			{"id":1,"method":"postcodeSearch","params":{"provider":"EndPoint","postcode":"{{{postcode}}}","includecommercial":false}}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/apiserver/postcode?callback=cb&jsonrpc={Uri.EscapeDataString(jsonPayload)}",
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
			var json = JsonpRegex().Match(clientSideResponse.Content).Groups["json"].Value;

			using var jsonDoc = JsonDocument.Parse(json);

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var addressElement in jsonDoc.RootElement.GetProperty("result").EnumerateArray())
			{
				string[] addressParts =
				[
					addressElement.GetProperty("line1").GetString()!,
					addressElement.GetProperty("line2").GetString()!,
					addressElement.GetProperty("line3").GetString()!,
					addressElement.GetProperty("town").GetString()!,
				];

				var address = new Address
				{
					Property = string.Join(", ", addressParts.Where(p => !string.IsNullOrWhiteSpace(p))),
					Postcode = postcode,
					Uid = addressElement.GetProperty("udprn").GetString()!,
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
		// Prepare client-side request for the initial page load
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/about-my-area",
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare form submission with the selected address
		else if (clientSideResponse.RequestId == 1)
		{
			var cookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]);

			var hiddenFields = HiddenFieldRegex().Matches(clientSideResponse.Content)!;
			var hiddenFieldValues = hiddenFields
				.DistinctBy(x => x.Groups["name"].Value)
				.ToDictionary(
					x => x.Groups["name"].Value,
					x => x.Groups["value"].Value
				);

			var pageSessionId = hiddenFieldValues["ABOUTMYAREA_PAGESESSIONID"];
			var sessionId = hiddenFieldValues["ABOUTMYAREA_SESSIONID"];
			var nonce = hiddenFieldValues["ABOUTMYAREA_NONCE"];

			var formData = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "ABOUTMYAREA_PAGESESSIONID", pageSessionId },
				{ "ABOUTMYAREA_SESSIONID", sessionId },
				{ "ABOUTMYAREA_NONCE", nonce },
				{ "ABOUTMYAREA_VARIABLES", _addressSelectedVariables },
				{ "ABOUTMYAREA_UPRN", address.Uid! },
				{ "ABOUTMYAREA_POSTCODE", address.Postcode! },
				{ "ABOUTMYAREA_FORMACTION_NEXT", "ABOUTMYAREA_UPDATE" },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{_baseUrl}/apiserver/formsservice/http/processsubmission?pageSessionId={pageSessionId}&fsid={sessionId}&fsn={nonce}",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
					{ "cookie", cookies },
				},
				Body = formData,
				Options = new ClientSideOptions
				{
					FollowRedirects = false,
					Metadata =
					{
						{ "cookie", cookies },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Follow each redirect, carrying the session cookies, until the results page is reached
		else if (clientSideResponse.Headers.TryGetValue("location", out var location))
		{
			var cookies = clientSideResponse.Options.Metadata["cookie"];
			if (clientSideResponse.Headers.TryGetValue("set-cookie", out var setCookieHeader))
			{
				cookies = $"{cookies}; {ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader!)}";
			}

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = clientSideResponse.RequestId + 1,
				Url = new Uri(new Uri(_baseUrl), location).ToString(),
				Method = "GET",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "cookie", cookies },
				},
				Options = new ClientSideOptions
				{
					FollowRedirects = false,
					Metadata =
					{
						{ "cookie", cookies },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from the results page
		else
		{
			var variablesBase64 = SerializedVariablesRegex().Match(clientSideResponse.Content).Groups["variables"].Value;
			var variablesJson = Encoding.UTF8.GetString(Convert.FromBase64String(variablesBase64));

			using var variablesDoc = JsonDocument.Parse(variablesJson);

			var collectionDates = variablesDoc.RootElement
				.GetProperty("COLLECTIONDATES")
				.GetProperty("value");

			// Iterate through each bin colour's list of dates, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var service in collectionDates.EnumerateObject())
			{
				// Skip non-date properties, such as the calendar PDF links
				if (service.Value.ValueKind != JsonValueKind.Array)
				{
					continue;
				}

				foreach (var dateElement in service.Value.EnumerateArray())
				{
					var date = DateUtilities.ParseDateExact(dateElement.GetString()!, "yyyyMMdd");

					var binDay = new BinDay
					{
						Date = date,
						Address = address,
						Bins = ProcessingUtilities.GetMatchingBins(_binTypes, service.Name),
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
	}
}
