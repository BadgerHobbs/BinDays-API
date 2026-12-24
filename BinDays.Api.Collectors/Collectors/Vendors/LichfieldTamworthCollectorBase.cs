namespace BinDays.Api.Collectors.Collectors.Vendors;

using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Base collector implementation for councils using the joint Lichfield and Tamworth waste service.
/// </summary>
internal abstract partial class LichfieldTamworthCollectorBase : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public abstract string Name { get; }

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_collectionDatesUrl);

	/// <summary>
	/// Gets the garden waste bin, which is a different colour in each council's area.
	/// </summary>
	protected abstract Bin GardenWasteBin { get; }

	/// <summary>
	/// The list of bin types shared by both councils.
	/// </summary>
	/// <remarks>
	/// Food waste is collected every week with any of the black, blue or purple bins,
	/// and the lookup does not give dates for it.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Black Bin" ],
		},
		new()
		{
			Name = "Glass, Cans & Plastics Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Bin" ],
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Paper & Card Recycling (Purple Bin)",
			Colour = BinColour.Purple,
			Keys = [ "Purple Bin" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys =
			[
				"Black Bin",
				"Blue Bin",
				"Purple Bin",
				_foodWasteService,
			],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// The URL of the joint waste service's collection dates page.
	/// </summary>
	private const string _collectionDatesUrl = "https://www.lichfielddc.gov.uk/homepage/6/bin-collection-dates";

	/// <summary>
	/// The name of the food waste service on the collection dates page.
	/// </summary>
	private const string _foodWasteService = "Food Waste Caddy";

	/// <summary>
	/// Regex for the error alert shown in place of the results when an address has no collections.
	/// </summary>
	[GeneratedRegex(@"data-widget-name=""Bin collection search"">\s*<aside class=""alert alert--error""")]
	private static partial Regex NoCollectionsRegex();

	/// <summary>
	/// Regex for the services and their details from the collection cards.
	/// </summary>
	[GeneratedRegex(@"(?s)Your next </span>(?<service>[^<]+)<span class=""visually-hidden""> collection</span></h3>(?<details>.*?)</li>")]
	private static partial Regex ServiceRegex();

	/// <summary>
	/// Regex for the next collection date from the details of a collection card (e.g. "2nd January").
	/// </summary>
	[GeneratedRegex(@"<p class=""bin-collection-tasks__date"">(?<date>[^<]+)</p>")]
	private static partial Regex CollectionDateRegex();

	/// <summary>
	/// Regex for the ordinal suffixes of day numbers.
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
				Url = $"https://www.lichfielddc.gov.uk/bartec_ajax/{postcode}",
				Method = "POST",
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
			if (clientSideResponse.Content.Contains("No addresses found", StringComparison.Ordinal))
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var result in jsonDoc.RootElement.GetProperty("addresses").EnumerateArray())
			{
				var address = new Address
				{
					Property = result.GetProperty("label").GetString()!.Trim(),
					Postcode = postcode,
					Uid = result.GetProperty("uprn").GetString()!,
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
				Url = $"{_collectionDatesUrl}?uprn={address.Uid}",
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
			if (NoCollectionsRegex().IsMatch(clientSideResponse.Content))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var rawServices = ServiceRegex().Matches(clientSideResponse.Content)!;

			if (rawServices.Count == 0)
			{
				throw new InvalidOperationException("Unexpected collection dates page.");
			}

			// Iterate through each service, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawService in rawServices)
			{
				var service = rawService.Groups["service"].Value.Trim();
				var rawDate = CollectionDateRegex().Match(rawService.Groups["details"].Value);

				// Food waste can be listed with its weekday only (e.g. "Collected every Thursday"),
				// so it is included with the dated bins it goes out with instead
				if (service == _foodWasteService && !rawDate.Success)
				{
					continue;
				}

				var dateString = OrdinalSuffixRegex().Replace(rawDate.Groups["date"].Value.Trim(), string.Empty);

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateInferringYear(dateString, "d MMMM"),
					Address = address,
					Bins = ProcessingUtilities.GetMatchingBins([.. _binTypes, GardenWasteBin], service),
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
