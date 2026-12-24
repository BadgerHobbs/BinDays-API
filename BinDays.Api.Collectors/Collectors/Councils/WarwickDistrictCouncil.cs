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
/// Collector implementation for Warwick District Council.
/// </summary>
internal sealed partial class WarwickDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Warwick District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.warwickdc.gov.uk/info/20465/rubbish_waste_and_recycling/1892/how_to_check_your_bin_collection_day");

	/// <inheritdoc/>
	public override string GovUkId => "warwick";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for homes with a wheeled bin for refuse.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = [ "Refuse" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food Waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden Waste" ],
		},
	];

	/// <summary>
	/// The list of bin types for homes with a refuse sack collection. They supply their own sacks, and
	/// the council collects their recycling from red boxes or a blue-lidded bin under the same label.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _sackBinTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Any,
			Keys = [ "Refuse" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Mixed Recycling Box",
			Colour = BinColour.Red,
			Keys = [ "Recycling" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food Waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden Waste" ],
		},
	];

	/// <summary>
	/// The base URL of the council's property pages.
	/// </summary>
	private const string _propertyUrl = "https://estates7.warwickdc.gov.uk/PropertyPortal/Property";

	/// <summary>
	/// Regex for the addresses from the search results.
	/// </summary>
	[GeneratedRegex(@"<a href=""/PropertyPortal/Property/Details/(?<uid>\d+)"">\s*(?<address>[^<]+?)\s*</a>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the block of text for each service, holding its name, usual day and collection dates.
	/// </summary>
	[GeneratedRegex(@"<div class=""[^""]*waste-dates[^""]*"">(?<collections>.*?)</div>", RegexOptions.Singleline)]
	private static partial Regex ServiceBlockRegex();

	/// <summary>
	/// Regex for the service name, which is followed by the usual collection day.
	/// </summary>
	[GeneratedRegex(@"<strong>\s*(?<service>[^<]+?)\s*<br")]
	private static partial Regex ServiceRegex();

	/// <summary>
	/// Regex for the collection dates of a service. Dates moved by a bank holiday also have a day name.
	/// </summary>
	[GeneratedRegex(@"(?<date>\d{2}/\d{2}/\d{4})")]
	private static partial Regex CollectionDateRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "Postcode", postcode },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_propertyUrl}/Search",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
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
			if (clientSideResponse.Content.Contains("no properties match the criteria you entered", StringComparison.Ordinal))
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			if (rawAddresses.Count == 0)
			{
				throw new InvalidOperationException("Unexpected address search page.");
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var address = new Address
				{
					Property = WebUtility.HtmlDecode(rawAddress.Groups["address"].Value),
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
				Url = $"{_propertyUrl}/Recycling/{address.Uid}",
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
			// An address with no collections redirects to its property details page
			if (clientSideResponse.Content.Contains("<h1>Property Details</h1>", StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var rawServiceBlocks = ServiceBlockRegex().Matches(clientSideResponse.Content)!;

			if (rawServiceBlocks.Count == 0)
			{
				throw new InvalidOperationException("Unexpected collections page.");
			}

			var hasSackCollection = rawServiceBlocks.Any(rawServiceBlock =>
				rawServiceBlock.Groups["collections"].Value.Contains("(Sack)", StringComparison.Ordinal)
			);
			var binTypes = hasSackCollection ? _sackBinTypes : _binTypes;

			// Iterate through each service, and create a bin day object for each of its dates
			var binDays = new List<BinDay>();
			foreach (Match rawServiceBlock in rawServiceBlocks)
			{
				var collections = rawServiceBlock.Groups["collections"].Value;
				var service = ServiceRegex().Match(collections).Groups["service"].Value;

				if (service == string.Empty)
				{
					throw new InvalidOperationException("Collection dates found without a service name.");
				}

				var rawDates = CollectionDateRegex().Matches(collections)!;

				if (rawDates.Count == 0)
				{
					throw new InvalidOperationException($"No collection dates found for service: {service}.");
				}

				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(binTypes, service);

				// Iterate through each date, and create a new bin day object
				foreach (Match rawDate in rawDates)
				{
					var date = DateUtilities.ParseDateExact(rawDate.Groups["date"].Value, "dd/MM/yyyy");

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
