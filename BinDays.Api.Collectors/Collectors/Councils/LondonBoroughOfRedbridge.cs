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
/// Collector implementation for London Borough of Redbridge.
/// </summary>
internal sealed partial class LondonBoroughOfRedbridge : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "London Borough of Redbridge";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://my.redbridge.gov.uk/RecycleRefuse");

	/// <inheritdoc/>
	public override string GovUkId => "redbridge";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// The council only names the service (e.g. "Rubbish"), so <see cref="GetBinDays"/> adds the container to the name.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Rubbish Wheelie Bin" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Red,
			Keys = [ "Rubbish Red Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Any,
			Keys = [ "Rubbish Communal Bin" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Glass, Plastic, Cans & Cartons Recycling",
			Colour = BinColour.Black,
			Keys = [ "Recycling Box" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling Box" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Any,
			Keys = [ "Recycling Wheelie Bin" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Any,
			Keys = [ "Recycling Communal Bin" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "Food waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden Waste" ],
			Type = BinType.Sack,
		},
	];

	/// <summary>
	/// Regex for the addresses from the search results.
	/// </summary>
	[GeneratedRegex(@"data-iscommercial=""(?<isCommercial>[^""]*)""[^>]*data-address-short=""(?<address>[^""]+)""[^>]*data-uprn=""(?<uid>\d+)""")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the section of the collections page for each service.
	/// </summary>
	[GeneratedRegex(@"<h3>(?<service>[^<]+)</h3>(?<content>(?:(?!<h3>).)*)", RegexOptions.Singleline)]
	private static partial Regex ServiceRegex();

	/// <summary>
	/// Regex for the collection dates from a service's section.
	/// </summary>
	[GeneratedRegex(@"-day-numeric[^>]*>\s*(?<day>\d+)\s*</div>\s*<div[^>]*-collection-month[^>]*>\s*(?<month>\w+ \d{4})\s*</div>")]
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
				Url = $"https://my.redbridge.gov.uk/Shared/SearchAddress?searchText={postcode}",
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
			if (clientSideResponse.Content.Contains("We could not locate any matching addresses", StringComparison.Ordinal))
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			if (rawAddresses.Count == 0)
			{
				throw new InvalidOperationException("Unexpected address search results.");
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				// The council's page doesn't show collections for commercial properties
				if (rawAddress.Groups["isCommercial"].Value == "True")
				{
					continue;
				}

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
				Url = $"https://my.redbridge.gov.uk/RecycleRefuse?Uprn={address.Uid}",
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
			// Iterate through each service, and get its collection dates
			var collections = new Dictionary<string, List<DateOnly>>();
			foreach (Match rawService in ServiceRegex().Matches(clientSideResponse.Content)!)
			{
				var service = rawService.Groups["service"].Value.Trim();
				var content = rawService.Groups["content"].Value;

				// A service without collections has a message instead of this heading
				if (!content.Contains("Upcoming collection dates:", StringComparison.Ordinal))
				{
					continue;
				}

				List<DateOnly> dates =
				[
					.. DateRegex().Matches(content)!.Select(rawDate => DateUtilities.ParseDateExact(
						$"{rawDate.Groups["day"].Value} {rawDate.Groups["month"].Value}",
						"d MMMM yyyy"
					)),
				];

				if (dates.Count == 0)
				{
					throw new InvalidOperationException($"No collection dates for service: {service}.");
				}

				collections.Add(service, dates);
			}

			// Recycling is weekly from boxes, but fortnightly from shared bins, and from the wheeled bins on
			// Eastern Avenue and Woodford Avenue
			var hasRecyclingBoxes = collections.TryGetValue("Recycling", out var recyclingDates)
				&& GetAverageDaysBetween(recyclingDates) <= 10;

			// Blocks of flats and flats above shops don't have food waste collections yet. A few houses don't either,
			// but they have recycling boxes.
			var isFlat = !hasRecyclingBoxes
				&& clientSideResponse.Content.Contains("Collections are not available to most flats yet", StringComparison.Ordinal);

			// Iterate through each service, and create a new bin day object for each of its dates
			var binDays = new List<BinDay>();
			foreach (var (service, dates) in collections)
			{
				// Flats above shops use red bags, collected every weekday
				var container = service switch
				{
					"Rubbish" when isFlat && GetAverageDaysBetween(dates) < 3 => "Rubbish Red Bag",
					"Rubbish" when isFlat => "Rubbish Communal Bin",
					"Rubbish" => "Rubbish Wheelie Bin",
					"Recycling" when hasRecyclingBoxes => "Recycling Box",
					"Recycling" when isFlat => "Recycling Communal Bin",
					"Recycling" => "Recycling Wheelie Bin",
					_ => service,
				};

				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, container);

				// Iterate through each date, and create a new bin day object
				foreach (var date in dates)
				{
					var binDay = new BinDay
					{
						Date = date,
						Address = address,
						Bins = matchedBins,
					};

					binDays.Add(binDay);
				}
			}

			if (binDays.Count == 0)
			{
				if (clientSideResponse.Content.Contains("We could not find any collection dates for refuse at this address", StringComparison.Ordinal))
				{
					throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
				}

				throw new InvalidOperationException("Unexpected collections page.");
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

	/// <summary>
	/// Gets the average number of days between collections, as bank holidays move some dates. Assumes weekly
	/// collections if there is only one date.
	/// </summary>
	private static int GetAverageDaysBetween(List<DateOnly> dates)
	{
		return dates.Count > 1
			? (dates[^1].DayNumber - dates[0].DayNumber) / (dates.Count - 1)
			: 7;
	}
}
