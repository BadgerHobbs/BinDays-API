namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Worcester City Council.
/// </summary>
internal sealed partial class WorcesterCityCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Worcester City Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://selfserve.worcester.gov.uk/wccroundlookup/wcc_search.jsp");

	/// <inheritdoc/>
	public override string GovUkId => "worcester";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// Homes that can't have wheelie bins use black and green sacks instead, but the council's lookup doesn't say which homes
	/// those are.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Non-recyclable waste collection" ],
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling collection" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden waste collection" ],
		},
	];

	/// <summary>
	/// Regex for the services and their next collection from the table rows.
	/// </summary>
	[GeneratedRegex(@"<td style=""width:40%"">\s*(?<service>[^<]+?)\s*</td>\s*<td style=""width:50%"">\s*<strong>\s*(?<collection>[^<]+?)\s*</strong>")]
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
				Url = $"https://selfserve.worcester.gov.uk/sw2AddressLookupWS/jaxrs/PostCode?simple=T&pcode={postcode}&authority=WCC&hidedummyuprn=1",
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
			foreach (var rawAddress in jsonDoc.RootElement.GetProperty("jArray").EnumerateArray())
			{
				// A postcode with no addresses returns a single entry with only a message
				if (rawAddress.TryGetProperty("norecsmsg", out _))
				{
					continue;
				}

				var address = new Address
				{
					Property = rawAddress.GetProperty("Address_Short").GetString()!.Trim(),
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
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "alAddrsel", address.Uid! },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://selfserve.worcester.gov.uk/wccroundlookup/HandleSearchScreen",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = requestBody,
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
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// An address with no collections (e.g. a business) gets a message instead of a table, so anything else is an error
			var rowCount = clientSideResponse.Content.Split("<tr>").Length - 1;
			var hasNoCollections = clientSideResponse.Content.Contains("we can't find your address in our bin round records", StringComparison.Ordinal);
			if (rawBinDays.Count != rowCount || (rowCount == 0 && !hasNoCollections))
			{
				throw new InvalidOperationException("Unexpected bin collection details.");
			}

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value;
				var collection = rawBinDay.Groups["collection"].Value;

				// Garden waste has no date for homes that haven't signed up, or while collections are paused for winter
				// (e.g. "Garden Waste Collections will commence from Tuesday 19th January 2027 and run until...")
				if (collection == "Not applicable" || collection.StartsWith("Garden Waste Collections", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(collection, "dddd dd/MM/yyyy"),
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
