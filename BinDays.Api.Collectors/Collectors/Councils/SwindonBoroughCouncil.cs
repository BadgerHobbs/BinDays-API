namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Swindon Borough Council.
/// </summary>
internal sealed partial class SwindonBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Swindon Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_collectionDaysUrl);

	/// <inheritdoc/>
	public override string GovUkId => "swindon";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector. The keys are the names of the icons on the council's page,
	/// as its stylesheet lists one for every kind of collection. An icon can show several containers.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "black-food-bin-icon", "black-bin-icon" ],
		},
		new()
		{
			Name = "General Waste Bags",
			Colour = BinColour.Blue,
			Keys = [ "rubbish-blue-bag-food-icon" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys =
			[
				"food-bin-icon",
				"rubbish-blue-bag-food-icon",
				"recycle-blue-weighted-food-icon",
			],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Paper & Cardboard Recycling",
			Colour = BinColour.Black,
			Keys = [ "recycle-blue-weighted" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Black,
			Keys = [ "recycle-blue-weighted" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Plastic & Metal Recycling",
			Colour = BinColour.Blue,
			Keys = [ "recycle-blue-weighted" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Textiles",
			Colour = BinColour.Any,
			Keys = [ "recycle-blue-weighted" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "garden-bin-icon" ],
		},
		new()
		{
			Name = "Garden Waste Bags",
			Colour = BinColour.Green,
			Keys = [ "garden-bag-icon" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Communal General Waste",
			Colour = BinColour.Grey,
			Keys = [ "refuse-communal-bin-icon" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Communal Paper & Cardboard Recycling",
			Colour = BinColour.Grey,
			Keys = [ "recycling-communal-bin-icon" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Communal Glass Recycling",
			Colour = BinColour.Grey,
			Keys = [ "recycling-communal-bin-icon" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Communal Plastic & Metal Recycling",
			Colour = BinColour.Grey,
			Keys = [ "recycling-communal-bin-icon" ],
			Type = BinType.Container,
		},
	];

	/// <summary>
	/// The URL of the council's page for finding collection days.
	/// </summary>
	private const string _collectionDaysUrl = "https://www.swindon.gov.uk/info/20122/rubbish_and_recycling_collection_days";

	/// <summary>
	/// Regex for the addresses from the address list.
	/// </summary>
	[GeneratedRegex(@"<option value='(?<uid>\d+)\|[^>]*>(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for each collection's icon, and the details up to the next collection.
	/// </summary>
	[GeneratedRegex(@"<div class=""bin-icons (?<icon>[^""]+)"">(?<details>.*?)(?=<div class=""bin-icons |\z)", RegexOptions.Singleline)]
	private static partial Regex CollectionRegex();

	/// <summary>
	/// Regex for the heading shown above each collection's dates.
	/// </summary>
	[GeneratedRegex(@"Next collection day")]
	private static partial Regex CollectionHeadingRegex();

	/// <summary>
	/// Regex for the next and following dates from a collection's details.
	/// </summary>
	[GeneratedRegex(@"<span class='(?:nextCollectionDate|even|odd)'>(?<date>[^<]+)</span>")]
	private static partial Regex DateRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _collectionDaysUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				// The council ignores the search without the (empty) submit button field
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "postcode", postcode },
					{ "post-code-submit", string.Empty },
				}),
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
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var address = new Address
				{
					Property = WebUtility.HtmlDecode(rawAddress.Groups["address"].Value).Trim(),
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
				Url = $"{_collectionDaysUrl}?addressList={address.Uid}&uprnSubmit=Yes",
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
			var rawCollections = CollectionRegex().Matches(clientSideResponse.Content)!;

			// Addresses without collections have the results heading, but no collections below it. Any other
			// page, or a collection that can't be read, must not be mistaken for an address without collections.
			if (!clientSideResponse.Content.Contains("Your collection dates for:")
				|| rawCollections.Count != CollectionHeadingRegex().Count(clientSideResponse.Content))
			{
				throw new InvalidOperationException("Unexpected collection dates page.");
			}

			// Iterate through each collection, and create a bin day object for each of its dates
			var binDays = new List<BinDay>();
			foreach (Match rawCollection in rawCollections)
			{
				var icon = rawCollection.Groups["icon"].Value;
				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, icon);
				var rawDates = DateRegex().Matches(rawCollection.Groups["details"].Value)!;

				if (rawDates.Count == 0)
				{
					throw new InvalidOperationException($"No collection dates found for \"{icon}\".");
				}

				// Iterate through each date, and create a new bin day object
				foreach (Match rawDate in rawDates)
				{
					var binDay = new BinDay
					{
						Date = DateUtilities.ParseDateExact(rawDate.Groups["date"].Value.Trim(), "dddd, d MMMM yyyy"),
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
