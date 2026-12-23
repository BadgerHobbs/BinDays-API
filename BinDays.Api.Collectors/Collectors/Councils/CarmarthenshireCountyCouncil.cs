namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Carmarthenshire County Council.
/// </summary>
internal sealed partial class CarmarthenshireCountyCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Carmarthenshire County Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.carmarthenshire.gov.wales/home/council-services/recycling-bins-and-litter/recycling-bin-collections/");

	/// <inheritdoc/>
	public override string GovUkId => "carmarthenshire";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// Homes on the Separated Recycling service (since November 2026) have a sack for each material, while other homes
	/// still use blue bags for mixed recycling.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue bags" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Paper Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue sack" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Cardboard Recycling",
			Colour = BinColour.Orange,
			Keys = [ "Orange sack" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Metals, Plastics & Cartons Recycling",
			Colour = BinColour.Red,
			Keys = [ "Red sack" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Household Batteries",
			Colour = BinColour.White,
			Keys = [ "Small white sack" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food waste bin" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Black bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Black,
			Keys = [ "Black box" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden waste" ],
		},
		new()
		{
			Name = "Hygiene & Nappy Waste",
			Colour = BinColour.Purple,
			Keys = [ "Hygiene and nappy waste" ],
			Type = BinType.Bag,
		},
	];

	/// <summary>
	/// Regex for the bin days from the data. The service is the container label for the main collections,
	/// and the section heading for the garden and hygiene collections. A match never runs into the next service, as
	/// garden waste has no date while its collections are paused for the winter.
	/// </summary>
	[GeneratedRegex(@"(?:<p class=""text-center"">\s*(?<service>[^<\s][^<]*?)\s*<br|<h2[^>]*>\s*(?<service>[^<]+?)\s*</h2>)(?:(?!<h2|<p class=""text-center"">\s*[^<\s])[\s\S])*?<strong>(?<date>\d{2}/\d{2}/\d{4})</strong>")]
	private static partial Regex BinDaysRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"https://www.carmarthenshire.gov.wales/Umbraco/Api/ApiNewAddress/Get?postcode={postcode}",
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
			var rawAddresses = jsonDoc.RootElement.EnumerateArray();

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in rawAddresses)
			{
				var address = new Address
				{
					Property = rawAddress.GetProperty("text").GetString()!.Trim(),
					Postcode = postcode,
					Uid = rawAddress.GetProperty("value").GetString()!,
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
			// The language is required, the collections are not returned without it
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"https://www.carmarthenshire.gov.wales/umbraco/Surface/SurfaceKerbsiteRecyclingChecker/GetRecyclingInfo?uprn={address.Uid}&lang=en-GB",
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
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value;

				// These bags of plastic film go inside the red sack, so they aren't a container of their own
				if (service == "Single-use red bags")
				{
					continue;
				}

				var date = DateUtilities.ParseDateExact(rawBinDay.Groups["date"].Value, "dd/MM/yyyy");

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
