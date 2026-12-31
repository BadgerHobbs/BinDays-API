namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// Collector implementation for West Northamptonshire Council.
/// </summary>
internal sealed class WestNorthamptonshireCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "West Northamptonshire Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.westnorthants.gov.uk/bin-collection-services/bin-collection-day");

	/// <inheritdoc/>
	public override string GovUkId => "west-northamptonshire";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// The keys include the quotes around the council's JSON value, as "recycling" is also the start of "recycling_boxes".
	/// "waste" and "recycling-boxes" are other values the council's own page accepts for the same collections.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys =
			[
				"\"refuse\"",
				"\"waste\"",
			],
		},
		new()
		{
			Name = "General Waste Sacks",
			Colour = BinColour.Black,
			Keys = [ "\"sacks\"" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "\"recycling\"" ],
		},
		new()
		{
			Name = "Mixed Recycling Sacks",
			Colour = BinColour.Clear,
			Keys =
			[
				"\"recycling_boxes\"",
				"\"recycling-boxes\"",
			],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "\"food\"" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "\"garden\"" ],
		},
	];

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				// Without a limit only the first 25 addresses are returned, and a limit of 200 is ignored
				Url = $"https://api.westnorthants.digital/address-search/postcode/{postcode.Replace(" ", string.Empty)}?defaultSearch=false&recordLimit=100",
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
			if (clientSideResponse.Content.Contains("no records with that postcode were found", StringComparison.Ordinal))
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			using var jsonDocument = JsonDocument.Parse(clientSideResponse.Content);
			var rawAddresses = jsonDocument.RootElement.GetProperty("addresses");

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in rawAddresses.EnumerateArray())
			{
				// The search also covers North Northamptonshire, which is a different council
				if (rawAddress.GetProperty("unitary").GetString()! != "West")
				{
					continue;
				}

				var address = new Address
				{
					Property = rawAddress.GetProperty("single_line_address").GetString()!.Trim(),
					Postcode = postcode,
					Uid = rawAddress.GetProperty("uprn").GetInt64().ToString(),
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
				Url = $"https://api.westnorthants.digital/openapi/v1/unified-waste-collections/{address.Uid}",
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
			// An address with no collections has an empty list of collection items
			using var jsonDocument = JsonDocument.Parse(clientSideResponse.Content);
			var rawBinDays = jsonDocument.RootElement.GetProperty("collectionItems");

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var rawBinDay in rawBinDays.EnumerateArray())
			{
				var date = DateUtilities.ParseDateExact(rawBinDay.GetProperty("date").GetString()!, "yyyy-MM-dd");

				// Match on the raw JSON text, as its quotes make the match exact
				var service = rawBinDay.GetProperty("type").GetRawText();
				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, service);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = matchedBinTypes,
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
