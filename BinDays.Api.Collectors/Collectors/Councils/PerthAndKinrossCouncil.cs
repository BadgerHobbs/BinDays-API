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
	/// The collection date changes the council has published for Christmas 2026 and New Year 2027.
	/// </summary>
	/// <remarks>
	/// From https://www.pkc.gov.uk/festive-collections, which says "There will be no household or commercial collections
	/// on 25 and 26 December or 1 and 2 January". Friday collections are left unchanged: in "Western Edge, Muirton,
	/// Tulloch, Auld Bond, Bracken Brae, Bridgend, Corsie Hill, and Invergowrie" they move to the Thursday before, and in
	/// "any other area of Perth and Kinross" to the Sunday after, but neither the address nor the council's calendar says
	/// which area a property is in.
	/// </remarks>
	private static readonly IReadOnlyCollection<DateChange> _dateChanges =
	[
		// "collections due on Saturday 26 December will take place on Monday 28 December"
		new()
		{
			From = new(2026, 12, 26),
			To = new(2026, 12, 28),
		},
		// "collections due on Saturday 2 January will take place on Monday 4 January"
		new()
		{
			From = new(2027, 1, 2),
			To = new(2027, 1, 4),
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
	/// Regex to extract date and type entries from the DatesForCalendarCreation field.
	/// </summary>
	[GeneratedRegex(@"\{ date: '(?<date>[^']+)', type: '(?<type>[^']+)'\}")]
	private static partial Regex CalendarDateRegex();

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
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 1)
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
				RequestId = 2,
				Url = $"{_baseUrl}/apibroker/runLookup?id=673dc0e5e5bd0&sid={sessionId}",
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
		else if (clientSideResponse.RequestId == 2)
		{
			using var jsonDocument = JsonDocument.Parse(clientSideResponse.Content);
			var datesString = jsonDocument.RootElement
				.GetProperty("integration")
				.GetProperty("transformed")
				.GetProperty("rows_data")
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

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays, _dateChanges),
			};

			return getBinDaysResponse;
		}

		throw new InvalidOperationException("Invalid client-side request.");
	}
}
