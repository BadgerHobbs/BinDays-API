namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// Collector implementation for Huntingdonshire District Council.
/// </summary>
internal sealed class HuntingdonshireDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Huntingdonshire District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://huntingdonshire.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "huntingdonshire";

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
			Keys = [ "\"Refuse\"" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Blue,
			Keys = [ "\"Refuse (Sacks)\"" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Blue,
			Keys = [ "\"Recycling\"" ],
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Green,
			Keys = [ "\"Recycling (Sacks)\"" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "\"Garden\"" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "\"Food\"" ],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// The authority key used by the council API.
	/// </summary>
	private const string _authority = "HDC";

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var requestUrl = $"https://huntingdonshire.gov.uk/address/search?postcode={postcode}&authority={_authority}";
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = requestUrl,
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
			using var addressesJson = JsonDocument.Parse(clientSideResponse.Content);
			var rawAddresses = addressesJson.RootElement.GetProperty("addresses").EnumerateArray();

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in rawAddresses)
			{
				var houseNumber = rawAddress.GetProperty("houseNumber").GetString()!;
				var street = rawAddress.GetProperty("street").GetString()!;
				var town = rawAddress.GetProperty("town").GetString()!;
				var addressPostcode = rawAddress.GetProperty("postCode").GetString()!;
				var property = string.Join(", ", new[] { houseNumber, street, town, addressPostcode }.Where(part => !string.IsNullOrWhiteSpace(part)));

				var address = new Address
				{
					Property = property.Trim(),
					Postcode = postcode,
					Uid = rawAddress.GetProperty("id").GetString()!,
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
			var requestUrl = $"https://servicelayer3c.azure-api.net/wastecalendar/collection/search/{address.Uid!}/?authority={_authority}";
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = requestUrl,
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
			using var collectionsJson = JsonDocument.Parse(clientSideResponse.Content);
			var rawCollections = collectionsJson.RootElement.GetProperty("collections").EnumerateArray();

			// Iterate through each collection, and create a new bin day object for each round
			var binDays = new List<BinDay>();
			foreach (var rawCollection in rawCollections)
			{
				var date = DateUtilities.ParseDateExact(rawCollection.GetProperty("date").GetString()![..10], "yyyy-MM-dd");

				foreach (var rawRoundType in rawCollection.GetProperty("roundTypes").EnumerateArray())
				{
					// Match with the quotes included, so that "Refuse" doesn't also match "Refuse (Sacks)"
					var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, rawRoundType.GetRawText());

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
}
