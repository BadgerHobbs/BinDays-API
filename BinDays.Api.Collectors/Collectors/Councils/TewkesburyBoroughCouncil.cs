namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// Collector implementation for Tewkesbury Borough Council.
/// </summary>
internal sealed class TewkesburyBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Tewkesbury Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://tewkesbury.gov.uk/services/waste-and-recycling/");

	/// <inheritdoc/>
	public override string GovUkId => "tewkesbury";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// Each key is a service from the council's lookup, with "NarrowAccess" added for homes on the round served by a
	/// small vehicle, which use sacks instead of wheeled bins.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Green,
			Keys = [ "refuse Standard" ],
		},
		new()
		{
			Name = "General Waste (Reusable Sack)",
			Colour = BinColour.Black,
			Keys = [ "refuse NarrowAccess" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "recycling Standard" ],
		},
		new()
		{
			Name = "Mixed Recycling (Reusable Sacks)",
			Colour = BinColour.Blue,
			Keys = [ "recycling NarrowAccess" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "food" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "garden" ],
		},
	];

	/// <summary>
	/// The base URL of the council's lookup.
	/// </summary>
	private const string _apiBaseUrl = "https://api-2.tewkesbury.gov.uk/incab";

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_apiBaseUrl}/properties/{postcode}/lookup",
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

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var addressElement in jsonDoc.RootElement.GetProperty("body").EnumerateArray())
			{
				var address = new Address
				{
					Property = addressElement.GetProperty("fullAddress").GetString()!.Trim(),
					Postcode = postcode,
					Uid = addressElement.GetProperty("uprn").GetString()!,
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
		// Prepare client-side request for getting bin days
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_apiBaseUrl}/rounds/{address.Uid}/next-collection",
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			// Iterate through each service, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var service in jsonDoc.RootElement.EnumerateObject())
			{
				// The council's page allows for a service without a next collection
				if (service.Value.ValueKind == JsonValueKind.Null
					|| service.Value.GetProperty("nextCollectionDate").ValueKind == JsonValueKind.Null)
				{
					continue;
				}

				// The date is followed by a time (e.g. "2027-01-02T02:00:00.000Z")
				var collectionDate = service.Value.GetProperty("nextCollectionDate").GetString()!.Split('T')[0];

				var round = service.Value.GetProperty("narrowAccessRound").GetBoolean() ? "NarrowAccess" : "Standard";

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(collectionDate, "yyyy-MM-dd"),
					Address = address,
					Bins = ProcessingUtilities.GetMatchingBins(_binTypes, $"{service.Name} {round}"),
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
}
