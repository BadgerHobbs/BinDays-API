namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Guildford Borough Council.
/// </summary>
internal sealed partial class GuildfordBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Guildford Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_binCollectionsUrl);

	/// <inheritdoc/>
	public override string GovUkId => "guildford";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Refuse" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden Waste" ],
		},
	];

	/// <summary>
	/// The URL of the council's bin collections page.
	/// </summary>
	private const string _binCollectionsUrl = "https://my.guildford.gov.uk/customers/s/view-bin-collections";

	/// <summary>
	/// Regex for the Salesforce framework UID from the page content.
	/// </summary>
	[GeneratedRegex(@"""fwuid"":""(?<fwuid>[^""]+)""")]
	private static partial Regex FwuidRegex();

	/// <summary>
	/// Regex for the Salesforce application ID from the page content.
	/// </summary>
	[GeneratedRegex(@"APPLICATION@markup://siteforce:communityApp"":""(?<appId>[^""]+)""")]
	private static partial Regex AppIdRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the session tokens
		if (clientSideResponse == null)
		{
			var clientSideRequest = CreateInitialRequest();

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting addresses
		else if (clientSideResponse.RequestId == 1)
		{
			var clientSideRequest = CreateActionRequest(
				clientSideResponse,
				"r=6&other.AddressLookup.searchAddress=1",
				$$"""
				{
					"actions": [
						{
							"descriptor": "apex://AddressLookupController/ACTION$searchAddress",
							"params": {
								"searchCriteria": "{{postcode}}",
								"searchType": "1STEP"
							}
						}
					]
				}
				"""
			);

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
			var results = jsonDoc.RootElement.GetProperty("actions")[0].GetProperty("returnValue");

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var result in results.EnumerateArray())
			{
				var address = new Address
				{
					Property = result.GetProperty("FullAddress").GetString()!.Trim(),
					Postcode = postcode,
					// UPRN is a number field, so Salesforce can serialise it with an exponent (e.g. 1.0E11)
					Uid = result.GetProperty("UPRN").GetDecimal().ToString("0", CultureInfo.InvariantCulture),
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
		// Prepare client-side request for getting the session tokens
		if (clientSideResponse == null)
		{
			var clientSideRequest = CreateInitialRequest();

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 1)
		{
			var clientSideRequest = CreateActionRequest(
				clientSideResponse,
				"r=8&other.BinScheduleDisplayCmp.GetBinSchedules=1",
				$$"""
				{
					"actions": [
						{
							"descriptor": "apex://BinScheduleDisplayCmpController/ACTION$GetBinSchedules",
							"params": {
								"database": "domestic",
								"UPRN": "{{address.Uid}}"
							}
						}
					]
				}
				"""
			);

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
			var schedules = jsonDoc.RootElement.GetProperty("actions")[0]
				.GetProperty("returnValue")
				.GetProperty("FeatureSchedules");

			// The council shows "There are no active waste collection services at this property" for an empty list
			if (schedules.GetArrayLength() == 0)
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var schedule in schedules.EnumerateArray())
			{
				// Salesforce leaves out empty fields, so a service without a next collection has no date
				if (!schedule.TryGetProperty("NextDateFormatted", out var nextDate))
				{
					continue;
				}

				var service = schedule.GetProperty("FeatureName").GetString()!;
				var date = DateUtilities.ParseDateInferringYear(nextDate.GetString()!, "dddd, d MMMM");

				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, service);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = matchedBins,
				};

				binDays.Add(binDay);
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
	/// Creates the initial client-side request for getting the session tokens.
	/// </summary>
	/// <returns>The client-side request.</returns>
	private static ClientSideRequest CreateInitialRequest()
	{
		var clientSideRequest = new ClientSideRequest
		{
			RequestId = 1,
			Url = _binCollectionsUrl,
			Method = "GET",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
			},
		};

		return clientSideRequest;
	}

	/// <summary>
	/// Creates the client-side request for running a Salesforce action with the session tokens
	/// from the initial page response.
	/// </summary>
	/// <param name="clientSideResponse">The initial page response.</param>
	/// <param name="query">The query string identifying the action.</param>
	/// <param name="message">The JSON message describing the action.</param>
	/// <returns>The client-side request.</returns>
	private static ClientSideRequest CreateActionRequest(
		ClientSideResponse clientSideResponse,
		string query,
		string message)
	{
		var fwuid = FwuidRegex().Match(clientSideResponse.Content).Groups["fwuid"].Value;
		var appId = AppIdRegex().Match(clientSideResponse.Content).Groups["appId"].Value;

		var requestCookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(
			clientSideResponse.Headers["set-cookie"]
		);

		var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
		{
			{ "message", message },
			{
				"aura.context",
				$$"""
				{
					"mode": "PROD",
					"fwuid": "{{fwuid}}",
					"app": "siteforce:communityApp",
					"loaded": {
						"APPLICATION@markup://siteforce:communityApp": "{{appId}}"
					},
					"dn": [],
					"globals": {},
					"uad": true
				}
				"""
			},
			{ "aura.pageURI", "/customers/s/view-bin-collections" },
			{ "aura.token", "null" },
		});

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = 2,
			Url = $"https://my.guildford.gov.uk/customers/s/sfsites/aura?{query}",
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
				{ "cookie", requestCookies },
			},
			Body = requestBody,
		};

		return clientSideRequest;
	}
}
