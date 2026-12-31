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
/// Collector implementation for London Borough of Barnet.
/// </summary>
internal sealed partial class LondonBoroughOfBarnet : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "London Borough of Barnet";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_lookupUrl);

	/// <inheritdoc/>
	public override string GovUkId => "barnet";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "General Waste" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling Bin" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "Food Waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden" ],
		},
	];

	/// <summary>
	/// The URL of the council's bin collection day page.
	/// </summary>
	private const string _lookupUrl = "https://myforms.barnet.gov.uk/homepage/11/find-your-bin-collection-day";

	/// <summary>
	/// Regex for the addresses from the search results.
	/// </summary>
	[GeneratedRegex(@"<option\s+value=""(?<uid>\d+)""\s*>\s*(?<address>[^<]+?)\s*</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the services and their collection dates from the results page.
	/// </summary>
	[GeneratedRegex(@"bin-collection__heading"">(?<service>[^<]+)</h4>\s*</div>\s*<div[^>]*>\s*<p[^>]*>[^<]*</p>\s*<p class=""bin-collection__date"">(?<date>[^<]+)</p>")]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// Regex for the ordinal suffixes in the collection dates.
	/// </summary>
	[GeneratedRegex(@"(?<=\d)(st|nd|rd|th)")]
	private static partial Regex OrdinalSuffixRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_lookupUrl}?postcode={postcode}",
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
			if (clientSideResponse.Content.Contains("We could not find your property", StringComparison.Ordinal))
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
				Url = $"{_lookupUrl}?address={address.Uid}",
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
			if (clientSideResponse.Content.Contains("We have no collection information for this property", StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			if (rawBinDays.Count == 0)
			{
				throw new InvalidOperationException("Unexpected collections page.");
			}

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = WebUtility.HtmlDecode(rawBinDay.Groups["service"].Value).Trim();

				// Parse the date (e.g. "Monday, 28th December")
				var date = DateUtilities.ParseDateInferringYear(
					OrdinalSuffixRegex().Replace(rawBinDay.Groups["date"].Value.Trim(), ""),
					"dddd, d MMMM"
				);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = ProcessingUtilities.GetMatchingBins(_binTypes, service),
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
