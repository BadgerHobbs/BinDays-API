namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Thanet District Council.
/// </summary>
internal sealed partial class ThanetDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Thanet District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.thanet.gov.uk/online-services/your-collection-day/");

	/// <inheritdoc/>
	public override string GovUkId => "thanet";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// Each key is a type of collection from the council's lookup (e.g. "BlueRecycling"), followed by the kind of
	/// container: "Bin", "Bag", or "Communal" (shared by flats).
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Refuse Bin", "Refuse Communal" ],
		},
		new()
		{
			Name = "General Waste (Seagull-Proof Bag)",
			Colour = BinColour.Black,
			Keys = [ "Refuse Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "BlueRecycling Bin", "BlueRecycling Communal" ],
		},
		new()
		{
			Name = "Mixed Recycling (Clear Bag)",
			Colour = BinColour.Clear,
			Keys = [ "BlueRecycling Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Red,
			Keys = [ "RedRecycling Bin", "RedRecycling Communal" ],
		},
		new()
		{
			Name = "Paper & Card Recycling (Red Bag)",
			Colour = BinColour.Red,
			Keys = [ "RedRecycling Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "Food Bin" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Communal Food Waste",
			Colour = BinColour.Any,
			Keys = [ "Food Communal" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden Bin" ],
		},
	];

	/// <summary>
	/// The URL of the council's lookup.
	/// </summary>
	private const string _lookupUrl = "https://www.thanet.gov.uk/wp-content/mu-plugins/collection-day/incl/mu-collection-day-calls.php";

	/// <summary>
	/// Regex for the names of bags (e.g. "Paper &amp; Card - Redbag" and "Refuse - SEAGULL").
	/// </summary>
	[GeneratedRegex(@"(?i)bag|sack|seagull")]
	private static partial Regex BagRegex();

	/// <summary>
	/// Regex for the names of shared bins, including the largest size, which is only used for them.
	/// </summary>
	[GeneratedRegex(@"(?i)communal|1100")]
	private static partial Regex CommunalRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_lookupUrl}?searchAddress={postcode}",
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

			// The addresses are an object of UPRNs and addresses, but an empty array when there are none
			if (jsonDoc.RootElement.ValueKind == JsonValueKind.Array && jsonDoc.RootElement.GetArrayLength() == 0)
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var addressProperty in jsonDoc.RootElement.EnumerateObject())
			{
				var address = new Address
				{
					Property = addressProperty.Value.GetString()!.Trim(),
					Postcode = postcode,
					Uid = addressProperty.Name,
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
				Url = $"{_lookupUrl}?pAddress={address.Uid}",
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
			if (clientSideResponse.Content.Trim() == "No Results Found")
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			// Iterate through each collection, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var collection in jsonDoc.RootElement.EnumerateArray())
			{
				var name = collection.GetProperty("name").GetString()!;
				var type = collection.GetProperty("type").GetString()!;

				// The date is followed by a time (e.g. "30/12/2026 at 6:00am")
				var collectionDate = collection.GetProperty("nextDate").GetString()!.Split(' ')[0];

				var container = name switch
				{
					_ when BagRegex().IsMatch(name) => "Bag",
					_ when CommunalRegex().IsMatch(name) => "Communal",
					_ => "Bin",
				};

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(collectionDate, "dd/MM/yyyy"),
					Address = address,
					Bins = ProcessingUtilities.GetMatchingBins(_binTypes, $"{type} {container}: {name}"),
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
