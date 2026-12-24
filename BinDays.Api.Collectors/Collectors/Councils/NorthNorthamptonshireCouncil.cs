namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for North Northamptonshire Council.
/// </summary>
internal sealed partial class NorthNorthamptonshireCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "North Northamptonshire Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.northnorthants.gov.uk/bins/bin-collection-day");

	/// <inheritdoc/>
	public override string GovUkId => "north-northamptonshire";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector which are the same in every area.
	/// </summary>
	/// <remarks>
	/// The keys follow the list of containers used by the council's own bin collection checker.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys =
			[
				"Refuse bin 140",
				"Refuse bin 180",
				"Refuse bin 240",
				"Refuse bin 360",
				"Authorised bin",
			],
		},
		new()
		{
			Name = "Communal General Waste",
			Colour = BinColour.Any,
			Keys =
			[
				"Refuse bin 660",
				"Refuse bin 1100",
				"Refuse Chamberlain",
				"Refuse Palladin",
			],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Communal Mixed Recycling",
			Colour = BinColour.Any,
			Keys =
			[
				"Recycling 1100",
				"Recycling bin 1100",
			],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food Caddy" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Communal Food Waste",
			Colour = BinColour.Any,
			Keys = [ "Communal food bin" ],
			Type = BinType.Container,
		},
	];

	/// <summary>
	/// The bin types which differ between the areas of the former district councils, by the area code used in the
	/// names of the collections.
	/// </summary>
	/// <remarks>
	/// The council is replacing the bins of the former district councils with black bins, with a green lid for recycling
	/// and a brown lid for garden waste, so both the old and the new colours are in use. Bins with two possible colours
	/// are named after both, with the same swatch as <see cref="BinColour.Any"/>, which is used for more than two.
	/// Recycling bins are blue in the Kettering area, and blue or brown in the Corby area. Garden waste bins are grey or
	/// green in the Kettering area, and green in the Corby area. The other two areas have no code, and already use green
	/// and brown.
	/// </remarks>
	private readonly Dictionary<string, IReadOnlyCollection<Bin>> _areaBinTypes = new()
	{
		{
			"KBC",
			[
				new()
				{
					Name = "Mixed Recycling",
					Colour = new("Blue/Green", "#9E9E9E"),
					Keys = _recyclingKeys,
				},
				new()
				{
					Name = "Garden Waste",
					Colour = BinColour.Any,
					Keys = _gardenWasteKeys,
				},
			]
		},
		{
			"CBC",
			[
				new()
				{
					Name = "Mixed Recycling",
					Colour = BinColour.Any,
					Keys = _recyclingKeys,
				},
				new()
				{
					Name = "Garden Waste",
					Colour = new("Green/Brown", "#9E9E9E"),
					Keys = _gardenWasteKeys,
				},
			]
		},
		{
			string.Empty,
			[
				new()
				{
					Name = "Mixed Recycling",
					Colour = BinColour.Green,
					Keys = _recyclingKeys,
				},
				new()
				{
					Name = "Garden Waste",
					Colour = BinColour.Brown,
					Keys = _gardenWasteKeys,
				},
			]
		},
	};

	/// <summary>
	/// The keys for household recycling bins, which are the same in every area.
	/// </summary>
	private static readonly IReadOnlyCollection<string> _recyclingKeys =
	[
		"Recycling 140",
		"Recycling 180",
		"Recycling 240",
	];

	/// <summary>
	/// The keys for garden waste bins, which are the same in every area.
	/// </summary>
	private static readonly IReadOnlyCollection<string> _gardenWasteKeys = ["Garden"];

	/// <summary>
	/// The base URL of the council's bin collection search.
	/// </summary>
	private const string _baseUrl = "https://cms.northnorthants.gov.uk/bin-collection-search";

	/// <summary>
	/// Regex for the code of the former district council from the names of the collections.
	/// </summary>
	[GeneratedRegex(@"Empty (?<area>KBC|CBC) Bin")]
	private static partial Regex AreaRegex();

	/// <summary>
	/// Regex for collections which don't say which bin they are for (e.g. "Empty KBC Bin ( x2 )").
	/// </summary>
	[GeneratedRegex(@"^Empty (?:KBC |CBC )?Bin(?:\s*\( x\d+ \))?$")]
	private static partial Regex UnnamedBinRegex();

	/// <summary>
	/// Regex for the timestamp from the start of a collection.
	/// </summary>
	[GeneratedRegex(@"^/Date\((?<timestamp>\d+)\)/$")]
	private static partial Regex TimestampRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/premiselist/{postcode}",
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

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in jsonDoc.RootElement.GetProperty("data").EnumerateArray())
			{
				var address = new Address
				{
					Property = rawAddress.GetProperty("Address").GetString()!.Trim(),
					Postcode = postcode,
					Uid = rawAddress.GetProperty("UPRN").GetString()!,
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
			// The council only has collections for the next 70 days
			var startDate = DateOnly.FromDateTime(DateTime.Now);
			var endDate = startDate.AddDays(70);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/calendarevents/{address.Uid}/{startDate:yyyy-MM-dd}/{endDate:yyyy-MM-dd}",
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
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			// The area is empty when no collection has a code. Garden waste may have no code when the others do.
			var area = AreaRegex().Match(clientSideResponse.Content).Groups["area"].Value;
			IReadOnlyCollection<Bin> binTypes = [.. _binTypes, .. _areaBinTypes[area]];

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var collection in jsonDoc.RootElement.EnumerateArray())
			{
				var service = collection.GetProperty("title").GetString()!;

				// Skip collections that don't say which bin they are for, as the council's own checker does
				if (UnnamedBinRegex().IsMatch(service))
				{
					continue;
				}

				// Collections start at the last second of the day in UTC
				var timestamp = TimestampRegex().Match(collection.GetProperty("start").GetString()!).Groups["timestamp"].Value;
				var date = DateOnly.FromDateTime(DateTimeOffset.FromUnixTimeMilliseconds(long.Parse(timestamp)).UtcDateTime);

				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(binTypes, service);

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
