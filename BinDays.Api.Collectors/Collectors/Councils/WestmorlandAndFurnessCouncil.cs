namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Westmorland and Furness Council.
/// </summary>
internal sealed partial class WestmorlandAndFurnessCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Westmorland and Furness Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.westmorlandandfurness.gov.uk/bins-recycling-and-street-cleaning/waste-collection-schedule");

	/// <inheritdoc/>
	public override string GovUkId => "westmorland-and-furness";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// The containers and colours differ between the areas of the former district councils, and neither the collections
	/// nor the address reliably shows which area it is in. General waste goes in a grey bin in the Barrow and South
	/// Lakeland areas and in blue bags in the Eden area. Recycling goes in a red bin and box in the Barrow area, a green
	/// box and two green bags in the Eden area, and two blue boxes and a blue bag in the South Lakeland area.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Any,
			Keys = [ "General Waste" ],
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Any,
			Keys = [ "Recyclable waste" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Any,
			Keys = [ "Garden waste" ],
		},
	];

	/// <summary>
	/// The base URL of the council's bin collection schedule pages.
	/// </summary>
	private const string _baseUrl = "https://www.westmorlandandfurness.gov.uk/bins-recycling-and-street-cleaning/waste-collection-schedule";

	/// <summary>
	/// Regex for the addresses from the data.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>\d+)""\s*>(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the bin days from the data.
	/// </summary>
	[GeneratedRegex(@"<time datetime=""(?<date>[^""]+)"">[^<]*</time>\s*</span>\s*<span class=""waste-collection__day--type"">\s*(?<service>[^<]+?)\s*<")]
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
				Url = $"{_baseUrl}/find?postcode={postcode}",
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
			// The council shows its empty search form again, with no message, when the postcode has no addresses
			if (clientSideResponse.Content.Contains("Enter a postcode to find out when your bins will be collected."))
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// Check for unexpected pages, as otherwise they would be reported as no addresses
			if (rawAddresses.Count == 0)
			{
				throw new InvalidOperationException("No addresses found on the address page.");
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
				Url = $"{_baseUrl}/view/{address.Uid}",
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
			// Addresses the council does not collect from show a message in place of the calendar
			if (clientSideResponse.Content.Contains("No collection schedule found"))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// Check for unexpected pages, as otherwise they would be reported as no bin days
			if (rawBinDays.Count == 0)
			{
				throw new InvalidOperationException("No collections found on the calendar page.");
			}

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value;
				var date = DateUtilities.ParseDateExact(rawBinDay.Groups["date"].Value, "yyyy-MM-dd");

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
