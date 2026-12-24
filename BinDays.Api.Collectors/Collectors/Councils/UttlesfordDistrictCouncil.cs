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
/// Collector implementation for Uttlesford District Council.
/// </summary>
internal sealed partial class UttlesfordDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Uttlesford District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://bins.uttlesford.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "uttlesford";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector. The keys are the file names of the bin images, as the
	/// text descriptions of the images in the council's table don't match the bins they show.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = [ "key-black" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Green,
			Keys = [ "key-green" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "key-brown" ],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// Regex for the addresses from the postcode search. The uid is the council's address ID and usual collection day.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>\d+-[^""]*)"">(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the address shown at the top of the collections page.
	/// </summary>
	[GeneratedRegex(@"Your results for:</strong><br>(?<address>[^<]*)</h2>")]
	private static partial Regex ResultAddressRegex();

	/// <summary>
	/// Regex for the rows of the collections table, holding the bin images and the collection date.
	/// </summary>
	[GeneratedRegex(@"<tr>\s*<td>(?<bins>.*?)</td>\s*<td>(?<date>[^<]+)</td>", RegexOptions.Singleline)]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// Regex for the file names of the bin images in a row of the collections table.
	/// </summary>
	[GeneratedRegex(@"<img src=""[^""]*/(?<service>[^""/]+)\.png""")]
	private static partial Regex ServiceRegex();

	/// <summary>
	/// Regex for the ordinal suffixes of collection dates.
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
				Url = $"https://bins.uttlesford.gov.uk/result.php?postcode={postcode.Replace(" ", string.Empty)}",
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
			// The council's page tells the user that the postcode wasn't found for either of these responses
			if (clientSideResponse.Content.Trim() is "no results" or "invalid")
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			if (rawAddresses.Count == 0)
			{
				throw new InvalidOperationException("Unexpected address search response.");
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
				Url = $"https://bins.uttlesford.gov.uk/collections.php?postcode={address.Postcode}&house={address.Uid}",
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
			var resultAddress = ResultAddressRegex().Match(clientSideResponse.Content);

			if (!resultAddress.Success)
			{
				throw new InvalidOperationException("Unexpected collections page.");
			}

			// An address ID the council doesn't hold gives a page with no address, but still with made-up dates
			if (string.IsNullOrWhiteSpace(resultAddress.Groups["address"].Value))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			if (rawBinDays.Count == 0)
			{
				throw new InvalidOperationException("No collection dates found on the collections page.");
			}

			// Iterate through each date, and create a bin day object for each of its bins
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var dateString = OrdinalSuffixRegex().Replace(rawBinDay.Groups["date"].Value.Trim(), string.Empty);
				var date = DateUtilities.ParseDateInferringYear(dateString, "dddd d MMMM");

				var rawServices = ServiceRegex().Matches(rawBinDay.Groups["bins"].Value)!;

				if (rawServices.Count == 0)
				{
					throw new InvalidOperationException($"No bins found for collection date: {dateString}.");
				}

				// Iterate through each bin image, and create a new bin day object
				foreach (Match rawService in rawServices)
				{
					var service = rawService.Groups["service"].Value;

					var binDay = new BinDay
					{
						Date = date,
						Address = address,
						Bins = ProcessingUtilities.GetMatchingBins(_binTypes, service),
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
