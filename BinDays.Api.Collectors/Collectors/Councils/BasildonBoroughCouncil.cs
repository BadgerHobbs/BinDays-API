namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// Collector implementation for Basildon Borough Council.
/// </summary>
internal sealed class BasildonBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Basildon Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://mybasildon.powerappsportals.com/check/where_i_live/");

	/// <inheritdoc/>
	public override string GovUkId => "basildon";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// The keys are the containers listed in the script of the council's lookup page.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Black Wheelie Bin" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Black Sacks" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = [ "Grey Lid Communal Bin" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Lid Communal Bin" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Plastic & Cans Recycling",
			Colour = BinColour.White,
			Keys = [ "White Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Plastic & Cans Recycling",
			Colour = BinColour.Red,
			Keys = [ "Red Lid Communal Bin" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Orange,
			Keys = [ "Orange Box" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Orange,
			Keys = [ "Orange Communal Bin" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Green Caddy" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Green Wheelie Communal Bin" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Green Wheelie Bin" ],
		},
		new()
		{
			Name = "Bulky Waste",
			Colour = BinColour.Any,
			Keys = [ "Bulky Waste" ],
			Type = BinType.Container,
		},
	];

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var requestBody = $$"""
			{
				"postcode": "{{postcode}}"
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://basildonportal.azurewebsites.net/api/listPropertiesByPostcode",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.ApplicationJson },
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
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in jsonDoc.RootElement.GetProperty("properties").EnumerateArray())
			{
				var address = new Address
				{
					Property = rawAddress.GetProperty("line1").GetString()!.Trim(),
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
		// Prepare client-side request for getting bin days
		if (clientSideResponse == null)
		{
			var requestBody = $$"""
			{
				"uprn": "{{address.Uid}}"
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://basildonportal.azurewebsites.net/api/getPropertyRefuseInformation",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.ApplicationJson },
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
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var services = jsonDoc.RootElement.GetProperty("refuse").GetProperty("available_services");

			// Iterate through each service, and create a new bin day object for each of its collections
			var binDays = new List<BinDay>();
			foreach (var serviceProperty in services.EnumerateObject())
			{
				var service = serviceProperty.Value;
				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, service.GetProperty("container").GetString()!);

				// Bulky waste has no dates until the resident books a collection
				if (service.TryGetProperty("booking", out var booking) && booking.ValueKind == JsonValueKind.Null)
				{
					continue;
				}

				var hasDates = false;
				foreach (var collection in new[] { "last", "current", "next" })
				{
					if (!service.TryGetProperty($"{collection}_collection_date", out var collectionDate))
					{
						continue;
					}

					hasDates = true;

					// The council crosses out these dates, such as garden waste without a subscription or suspended for winter
					if (!service.GetProperty($"{collection}_collection_active").GetBoolean())
					{
						continue;
					}

					var binDay = new BinDay
					{
						Date = DateUtilities.ParseDateExact(collectionDate.GetString()!, "yyyy-MM-dd"),
						Address = address,
						Bins = matchedBins,
					};

					binDays.Add(binDay);
				}

				if (!hasDates)
				{
					throw new InvalidOperationException($"No collection dates for service: {serviceProperty.Name}.");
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
