namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

/// <summary>
/// Collector implementation for Shropshire Council.
/// </summary>
internal sealed class ShropshireCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Shropshire Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://bins.shropshire.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "shropshire";

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes = [
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Purple,
			Keys = [ "recycling" ],
		},
		new()
		{
			Name = "Cardboard Recycling",
			Colour = BinColour.Blue,
			Keys = [ "recycling" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Garden & Food Waste",
			Colour = BinColour.Green,
			Keys = [ "garden" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "general" ],
		},
	];

	/// <summary>
	/// The council ID used by the bins website API.
	/// </summary>
	private const string _councilId = "32";

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreatePropertySearchRequest(postcode),
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var rawAddresses = jsonDoc.RootElement.GetProperty("data").EnumerateArray();

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in rawAddresses)
			{
				var address = new Address
				{
					Property = rawAddress.GetProperty("name").GetString()!.Trim(),
					Postcode = postcode,
					Uid = rawAddress.GetProperty("uprn").GetString()!,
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
		// Prepare client-side request for getting the point ID of the address
		if (clientSideResponse == null)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreatePropertySearchRequest(address.Postcode!),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 1)
		{
			// Find the point ID of the address by its UPRN
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var pointId = jsonDoc.RootElement.GetProperty("data").EnumerateArray()
				.First(rawAddress => rawAddress.GetProperty("uprn").GetString() == address.Uid)
				.GetProperty("id").GetString()!;

			var requestBody = $$"""
			{
				"pointId": "{{pointId}}",
				"pointType": "PointAddress",
				"councilId": "{{_councilId}}"
			}
			""";

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateApiRequest(2, "getCollectionDays", requestBody),
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 2)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var services = jsonDoc.RootElement.GetProperty("activeServices").EnumerateArray();

			// Iterate through each service's schedules, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var service in services)
			{
				var serviceName = service.GetProperty("serviceName").GetString()!;
				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, serviceName);

				foreach (var schedule in service.GetProperty("serviceSchedules").EnumerateArray())
				{
					// Parse the date (e.g. '2026-12-24T07:00:00+00:00'), keeping the council's calendar date
					var scheduledDate = schedule.GetProperty("currentScheduledDate").GetString()!;
					var date = DateOnly.FromDateTime(DateTimeOffset.Parse(scheduledDate, CultureInfo.InvariantCulture).DateTime);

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
	/// Creates the client-side request for searching properties by postcode.
	/// </summary>
	private static ClientSideRequest CreatePropertySearchRequest(string postcode)
	{
		var requestBody = $$"""
		{
			"councilId": "{{_councilId}}",
			"searchQuery": "{{postcode}}"
		}
		""";

		return CreateApiRequest(1, "getPropertySearch", requestBody);
	}

	/// <summary>
	/// Creates a client-side request for an endpoint of the bins website API.
	/// </summary>
	private static ClientSideRequest CreateApiRequest(int requestId, string endpoint, string requestBody)
	{
		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
			Url = $"https://bins.shropshire.gov.uk/api/{endpoint}",
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.ApplicationJson },
				// The website sends this placeholder token itself when no reCAPTCHA token is available
				{ "x-recaptcha-token", "BYPASS" },
			},
			Body = requestBody,
		};

		return clientSideRequest;
	}
}
