namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Fermanagh and Omagh District Council.
/// </summary>
internal sealed partial class FermanaghAndOmaghDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Fermanagh and Omagh District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.fermanaghomagh.com/services/environment-and-waste/waste-collection-calendar/");

	/// <inheritdoc/>
	public override string GovUkId => "fermanagh-omagh";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// Each home has either a brown bin for food and garden waste, or a caddy for food waste.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Black Landfill" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Recycling" ],
		},
		new()
		{
			Name = "Food & Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Brown Composting" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "Food" ],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// The base URL of the council's waste calendar look-up tool.
	/// </summary>
	private const string _calendarBaseUrl = "https://fermanaghomagh.isl-fusion.com";

	/// <summary>
	/// Regex for the addresses from the search results.
	/// </summary>
	[GeneratedRegex(@"<a href=""/view/(?<uid>[^/""]+)/"">(?<address>[^<]+)</a>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the address at the top of the calendar, which is missing when the uid isn't recognised.
	/// </summary>
	[GeneratedRegex(@"<h4 class=""text-center"">[^<]+</h4>")]
	private static partial Regex CalendarAddressRegex();

	/// <summary>
	/// Regex for the days in the calendar (e.g. "Friday 25th December" or "Friday 1st January 2027"), and their content.
	/// </summary>
	[GeneratedRegex(@"<abbr title=""(?<day>[A-Za-z]+ \d+)(?:st|nd|rd|th) (?<month>[A-Za-z]+)(?: \d{4})?"">(?<content>.*?)</td>", RegexOptions.Singleline)]
	private static partial Regex CalendarDayRegex();

	/// <summary>
	/// Regex for the services collected on a day, each of which is shown with an icon.
	/// </summary>
	[GeneratedRegex(@"<img[^>]*\stitle=""(?<service>[^""]+)""")]
	private static partial Regex ServiceRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_calendarBaseUrl}/address/{postcode}",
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
			var html = jsonDoc.RootElement.GetProperty("html").GetString()!;

			if (html.Contains("No results found", StringComparison.Ordinal))
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			var rawAddresses = AddressRegex().Matches(html)!;

			if (rawAddresses.Count == 0)
			{
				throw new InvalidOperationException("Unexpected address search results.");
			}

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
				Url = $"{_calendarBaseUrl}/view/{address.Uid}/",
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
			// An unrecognised uid shows an empty calendar, which would otherwise look like an address with no collections
			if (!CalendarAddressRegex().IsMatch(clientSideResponse.Content))
			{
				throw new InvalidOperationException("The calendar is not for a recognised address.");
			}

			var rawDays = CalendarDayRegex().Matches(clientSideResponse.Content)!;

			if (rawDays.Count == 0)
			{
				throw new InvalidOperationException("Unexpected calendar page.");
			}

			// Iterate through each day in the calendar
			var binDays = new List<BinDay>();
			foreach (Match rawDay in rawDays)
			{
				// The calendar only gives the year for dates in the next one, and covers about a month
				var date = DateUtilities.ParseDateInferringYear(
					$"{rawDay.Groups["day"].Value} {rawDay.Groups["month"].Value}",
					"dddd d MMMM"
				);

				// Iterate through each service, and create a new bin day object
				foreach (Match rawService in ServiceRegex().Matches(rawDay.Groups["content"].Value)!)
				{
					var binDay = new BinDay
					{
						Date = date,
						Address = address,
						Bins = ProcessingUtilities.GetMatchingBins(_binTypes, rawService.Groups["service"].Value),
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
