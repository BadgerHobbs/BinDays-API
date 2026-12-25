namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for London Borough of Wandsworth.
/// </summary>
internal sealed partial class LondonBoroughOfWandsworth : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "London Borough of Wandsworth";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.wandsworth.gov.uk/my-property/");

	/// <inheritdoc/>
	public override string GovUkId => "wandsworth";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for homes that put out their own sacks and caddy.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Any,
			Keys = [ "Rubbish/Garden waste" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Any,
			Keys = [ "Rubbish/Garden waste" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Clear,
			Keys = [ "Recycling" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "Food waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Small Electricals",
			Colour = BinColour.Any,
			Keys = [ "Small electrical items" ],
			Type = BinType.Bag,
		},
	];

	/// <summary>
	/// The list of bin types for communal containers, used by flats.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _communalBinTypes =
	[
		new()
		{
			Name = "Communal General Waste",
			Colour = BinColour.Any,
			Keys = [ "Rubbish" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Communal Mixed Recycling",
			Colour = BinColour.Orange,
			Keys = [ "Recycling" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Communal Food Waste",
			Colour = BinColour.Any,
			Keys = [ "Food waste" ],
		},
	];

	/// <summary>
	/// The URL of the council's property information page.
	/// </summary>
	private const string _propertyUrl = "https://www.wandsworth.gov.uk/my-property/";

	/// <summary>
	/// Regex for the addresses from the property select element options.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>\d+)"">(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for each service heading and the collections listed under it.
	/// </summary>
	[GeneratedRegex(@"<h4 class=""collection-heading"">\s*(?<service>[^<]+?)\s*</h4>(?<collections>.*?)(?=<h4|More about)", RegexOptions.Singleline)]
	private static partial Regex ServiceRegex();

	/// <summary>
	/// Regex for the next and previous collection dates of a service.
	/// </summary>
	[GeneratedRegex(@"<strong>(?:Next|Previous):</strong>\s*(?<date>[^<]*?)\s*<")]
	private static partial Regex CollectionDateRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_propertyUrl}?postcode={postcode}",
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
			if (clientSideResponse.Content.Contains("No matching addresses found", StringComparison.Ordinal))
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			if (rawAddresses.Count == 0)
			{
				throw new InvalidOperationException("Unexpected address search results page.");
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				// Two spaces separate the flat from the building (e.g. "Flat 1  36 Example Road")
				var addressParts = WebUtility.HtmlDecode(rawAddress.Groups["address"].Value)
					.Split("  ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

				var address = new Address
				{
					Property = string.Join(", ", addressParts),
					Postcode = postcode,
					Uid = rawAddress.Groups["uid"].Value,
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
				Url = $"{_propertyUrl}?UPRN={address.Uid}",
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
			if (clientSideResponse.Content.Contains("We could not find a collection day for this address", StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var rawServices = ServiceRegex().Matches(clientSideResponse.Content)!;

			if (rawServices.Count == 0)
			{
				throw new InvalidOperationException("Unexpected collections page.");
			}

			// Homes with communal bins have a "Rubbish" service, others have "Rubbish/Garden waste"
			var isCommunal = rawServices.Any(rawService => rawService.Groups["service"].Value == "Rubbish");
			var binTypes = isCommunal ? _communalBinTypes : _binTypes;

			// Iterate through each service, and create a bin day object for each of its dates
			var binDays = new List<BinDay>();
			foreach (Match rawService in rawServices)
			{
				var service = rawService.Groups["service"].Value;

				// Include the previous date, as today's collection is listed there once completed
				var rawDates = CollectionDateRegex().Matches(rawService.Groups["collections"].Value)!;

				if (rawDates.Count == 0)
				{
					throw new InvalidOperationException($"No collection dates found for service: {service}.");
				}

				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(binTypes, service);

				// Iterate through each date, and create a new bin day object
				foreach (Match rawDate in rawDates)
				{
					// Parse the date (e.g. "Monday 28 December 2026")
					var date = DateUtilities.ParseDateExact(
						rawDate.Groups["date"].Value,
						"dddd d MMMM yyyy"
					);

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
