namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// Collector implementation for Dover District Council.
/// </summary>
internal sealed class DoverDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Dover District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://portal.waste.dover.gov.uk/recycling-rubbish/property-search");

	/// <inheritdoc/>
	public override string GovUkId => "dover";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// The council lists the same services for homes with purple sacks, so <see cref="GetBinDays"/> renames them.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = [ "Domestic Refuse Collection" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Purple,
			Keys = [ "Purple Sack Home Refuse Collection" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Any,
			Keys = [ "Communal Refuse Collection" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Glass, Plastic, Cans & Cartons Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Domestic DMR Collection" ],
		},
		new()
		{
			Name = "Glass, Plastic, Cans & Cartons Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Purple Sack Home DMR Collection" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Glass, Plastic, Cans & Cartons Recycling",
			Colour = BinColour.Any,
			Keys = [ "Communal DMR Collection" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Black,
			Keys = [ "Domestic Paper/Card Collection" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Any,
			Keys = [ "Communal Paper/Card Collection" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Domestic Food Collection" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Any,
			Keys = [ "Communal Food Collection" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden" ],
		},
	];

	/// <summary>
	/// The council's identifier on the waste portal.
	/// </summary>
	private const string _councilId = "39";

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var requestBody = $$"""
			{
				"councilId": "{{_councilId}}",
				"searchQuery": "{{postcode}}"
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://portal.waste.dover.gov.uk/api/getPropertySearch",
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
			var rawAddresses = jsonDoc.RootElement.GetProperty("data");

			if (rawAddresses.GetArrayLength() == 0)
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in rawAddresses.EnumerateArray())
			{
				var address = new Address
				{
					Property = rawAddress.GetProperty("name").GetString()!.Trim(),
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
			var requestBody = $$"""
			{
				"councilId": "{{_councilId}}",
				"pointId": "{{address.Uid}}",
				"pointType": "PointAddress"
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://portal.waste.dover.gov.uk/api/getCollectionDays",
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
			var rawServices = jsonDoc.RootElement.GetProperty("activeServices");

			// Some blocks of flats have no services listed
			if (rawServices.GetArrayLength() == 0)
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			// Homes without space for bins have purple sacks delivered every 13 weeks
			var hasPurpleSacks = rawServices.EnumerateArray().Any(rawService =>
				rawService.GetProperty("serviceName").GetString() == "Deliver Refuse Bags"
			);

			// Iterate through each service, and create a new bin day object for each of its dates
			var binDays = new List<BinDay>();
			foreach (var rawService in rawServices.EnumerateArray())
			{
				// Exclude the purple sack delivery, as it isn't a collection
				if (rawService.GetProperty("serviceName").GetString() == "Deliver Refuse Bags")
				{
					continue;
				}

				// Homes with purple sacks use either a blue-lidded bin or a blue box for recycling, but the council
				// doesn't list which
				var service = rawService.GetProperty("serviceAltText").GetString()! switch
				{
					"Domestic Refuse Collection" when hasPurpleSacks => "Purple Sack Home Refuse Collection",
					"Domestic DMR Collection" when hasPurpleSacks => "Purple Sack Home DMR Collection",
					var serviceAltText => serviceAltText,
				};

				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, service);

				foreach (var rawSchedule in rawService.GetProperty("serviceSchedules").EnumerateArray())
				{
					// Use the current date rather than the original one, as it includes bank holiday changes
					var scheduledDate = TimeZoneInfo.ConvertTimeBySystemTimeZoneId(
						rawSchedule.GetProperty("currentScheduledDate").GetDateTimeOffset(),
						"Europe/London"
					);

					var binDay = new BinDay
					{
						Date = DateOnly.FromDateTime(scheduledDate.DateTime),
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
