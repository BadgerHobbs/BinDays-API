namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Wokingham Borough Council.
/// </summary>
internal sealed partial class WokinghamBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Wokingham Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_lookupUrl);

	/// <inheritdoc/>
	public override string GovUkId => "wokingham";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// The lookup has no entry for food waste, as the council collects it on every rubbish and recycling day.
	/// Homes without space for a bin use blue bags for general waste, but the lookup doesn't say which homes those are.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Household waste" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Black,
			Keys =
			[
				"Household waste",
				"Recycling",
			],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden waste" ],
		},
	];

	/// <summary>
	/// The URL of the council's collection day lookup, which every step of its form is posted to.
	/// </summary>
	private const string _lookupUrl = "https://www.wokingham.gov.uk/rubbish-and-recycling/waste-collection/find-your-bin-collection-day";

	/// <summary>
	/// The ID of the lookup form.
	/// </summary>
	private const string _formId = "waste_collection_api_form";

	/// <summary>
	/// Regex for the addresses from the address options.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>\d+)""[^>]*>(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the form build ID, which links the date request to the address search.
	/// </summary>
	[GeneratedRegex(@"name=""form_build_id"" value=""(?<formBuildId>[^""]+)""")]
	private static partial Regex FormBuildIdRegex();

	/// <summary>
	/// Regex for the collection cards, which have either a date (e.g. "Today 23/12/2026") or "No collection".
	/// </summary>
	[GeneratedRegex(@"<h3[^>]*>\s*(?<service>[^<]+?)\s*</h3>\s*(?:<p[^>]*>[^<]*</p>\s*)?<span\s+class=""card__date"">\s*(?:No collection|\w+ (?<date>\d{2}/\d{2}/\d{4}))\s*</span>")]
	private static partial Regex CollectionRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateAddressSearchRequest(postcode),
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 1)
		{
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// A postcode with no addresses gets a message saying so, so anything else is an error
			if (rawAddresses.Count == 0 && !clientSideResponse.Content.Contains("no results were found"))
			{
				throw new InvalidOperationException("Unexpected address search page.");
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
		// Prepare client-side request for searching for the address, as the council only gives dates for a search it has just done
		if (clientSideResponse == null)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateAddressSearchRequest(address.Postcode!),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 1)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _lookupUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "postcode_search", address.Postcode! },
					{ "address_options", address.Uid! },
					{ "op", "Show collection dates" },
					{ "form_build_id", FormBuildIdRegex().Match(clientSideResponse.Content).Groups["formBuildId"].Value },
					{ "form_id", _formId },
				}),
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 2)
		{
			var rawCollections = CollectionRegex().Matches(clientSideResponse.Content)!;

			// An address with no collections still gets a card for each service, so anything else is an error
			var cardCount = clientSideResponse.Content.Split("card--waste").Length - 1;
			if (rawCollections.Count == 0 || rawCollections.Count != cardCount)
			{
				throw new InvalidOperationException("Unexpected collection dates page.");
			}

			// Iterate through each collection, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawCollection in rawCollections)
			{
				// Skip services the council doesn't collect from this address
				if (!rawCollection.Groups["date"].Success)
				{
					continue;
				}

				var service = rawCollection.Groups["service"].Value;
				var date = DateUtilities.ParseDateExact(rawCollection.Groups["date"].Value, "dd/MM/yyyy");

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

	/// <summary>
	/// Creates the client-side request for searching for addresses by postcode.
	/// </summary>
	private static ClientSideRequest CreateAddressSearchRequest(string postcode)
	{
		return new ClientSideRequest
		{
			RequestId = 1,
			Url = _lookupUrl,
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
			},
			Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "postcode_search", postcode },
				{ "op", "Find Address" },
				{ "form_id", _formId },
			}),
		};
	}
}
