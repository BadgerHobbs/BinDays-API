namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// Collector implementation for Orkney Islands Council.
/// </summary>
internal sealed class OrkneyIslandsCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Orkney Islands Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.orkney.gov.uk/bin-collections");

	/// <inheritdoc/>
	public override string GovUkId => "orkney-islands";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// General waste is collected in grey bins, except on the outer isles, where it is collected in black bags.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = [ "general_waste bin" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "general_waste bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Paper & Metal Recycling",
			Colour = BinColour.Green,
			Keys = [ "paper_and_metal" ],
		},
		new()
		{
			Name = "Glass & Plastic Recycling",
			Colour = BinColour.Green,
			Keys = [ "glass_and_plastic" ],
		},
	];

	/// <summary>
	/// The base URL for the council's address and collection lookups.
	/// </summary>
	private const string _baseUrl = "https://www.orkney.gov.uk/actions/_orkney";

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/address/search?q={postcode}",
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
			using var jsonDocument = JsonDocument.Parse(clientSideResponse.Content);
			var addressElements = jsonDocument.RootElement.GetProperty("addresses").EnumerateArray();

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var addressElement in addressElements)
			{
				var address = new Address
				{
					Property = addressElement.GetProperty("address").GetString()!.Trim(),
					Postcode = postcode,
					Uid = addressElement.GetProperty("addressId").GetString()!.Trim(),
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
				Url = $"{_baseUrl}/bin-collection/lookup-address?addressId={address.Uid!}",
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
			using var jsonDocument = JsonDocument.Parse(clientSideResponse.Content);

			// The council gives no collections for an address on the boundary of more than one collection area
			if (jsonDocument.RootElement.TryGetProperty("code", out var code) && code.GetString() == "AMBIGUOUS_AREA")
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var collectionArea = jsonDocument.RootElement.GetProperty("binCollectionArea");

			// Mainland areas are numbered, e.g. "Area 3", while each isle is its own area. Shapinsay is the only isle with bins.
			var area = collectionArea.GetProperty("area").GetString()!;
			var generalWasteContainer = area.StartsWith("Area ", StringComparison.Ordinal) || area == "Shapinsay" ? "bin" : "bag";

			// Iterate through each service, skipping the area's name
			var binDays = new List<BinDay>();
			foreach (var service in collectionArea.EnumerateObject())
			{
				if (service.Name == "area")
				{
					continue;
				}

				var serviceName = service.Name == "general_waste" ? $"{service.Name} {generalWasteContainer}" : service.Name;

				// Iterate through each collection of the service, and create a new bin day object
				foreach (var collection in service.Value.EnumerateArray())
				{
					var binDay = new BinDay
					{
						Date = DateUtilities.ParseDateExact(collection.GetProperty("date").GetString()!, "yyyy-MM-dd"),
						Address = address,
						Bins = ProcessingUtilities.GetMatchingBins(_binTypes, serviceName),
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
}
