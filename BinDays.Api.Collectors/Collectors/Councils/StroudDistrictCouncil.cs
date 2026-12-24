namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Stroud District Council.
/// </summary>
internal sealed partial class StroudDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Stroud District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.stroud.gov.uk/my-house");

	/// <inheritdoc/>
	public override string GovUkId => "stroud";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// Food waste has no date of its own: the council's lookup says it is collected on the same days as rubbish and
	/// recycling. Homes unsuitable for wheeled bins use beige sacks and a green bag, but the lookup doesn't say which.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = [ "Rubbish" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling" ],
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "Rubbish", "Recycling" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden" ],
		},
	];

	/// <summary>
	/// Regex for the next rubbish and recycling collection dates.
	/// </summary>
	[GeneratedRegex(@"id=""next(?<service>Rubbish|Recycling)DateContainer"">(?<date>[^<]+)</strong>")]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// Regex for the next garden waste collection date. Over winter, a message about the break is shown in its place.
	/// </summary>
	[GeneratedRegex(@"id=""gardenWasteDay"">\s*<strong>\s*(?<date>[A-Za-z]+ \d{1,2} [A-Za-z]+ \d{4})\s*</strong>")]
	private static partial Regex GardenBinDayRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the first page of addresses
		if (clientSideResponse == null)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateAddressesRequest(postcode, 0, string.Empty),
			};

			return getAddressesResponse;
		}
		// Process addresses from response, following pagination as required
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			// Restore addresses accumulated from previous pages
			var addresses = new List<Address>();
			foreach (var accumulatedAddress in clientSideResponse.Options.Metadata["addresses"].Split('\n', StringSplitOptions.RemoveEmptyEntries))
			{
				var parts = accumulatedAddress.Split('|', 2);

				var address = new Address
				{
					Property = parts[1],
					Postcode = postcode,
					Uid = parts[0],
				};

				addresses.Add(address);
			}

			// Iterate through each address, and create a new address object
			foreach (var rawAddress in jsonDoc.RootElement.GetProperty("addressList").EnumerateArray())
			{
				var address = new Address
				{
					Property = rawAddress.GetProperty("address").GetString()!,
					Postcode = postcode,
					Uid = rawAddress.GetProperty("uprn").GetString()!,
				};

				addresses.Add(address);
			}

			// Request the next page of results until all addresses have been collected (the API returns 14 per page,
			// and its page count rounds down, so it misses a final partial page)
			var page = jsonDoc.RootElement.GetProperty("page").GetInt32();
			if (jsonDoc.RootElement.GetProperty("count").GetInt32() > 0 && addresses.Count < jsonDoc.RootElement.GetProperty("totalCount").GetInt32())
			{
				// Iterate through each address, and serialise it to carry forward to the next page
				var serialisedAddresses = new List<string>();
				foreach (var address in addresses)
				{
					serialisedAddresses.Add($"{address.Uid}|{address.Property}");
				}

				var nextPageResponse = new GetAddressesResponse
				{
					NextClientSideRequest = CreateAddressesRequest(postcode, page + 1, string.Join('\n', serialisedAddresses)),
				};

				return nextPageResponse;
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
				Url = $"https://www.stroud.gov.uk/my-house?uprn={address.Uid}&postcode={address.Postcode}",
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
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// The council shows dates for every address, so none means the address wasn't recognised or the page has changed
			if (rawBinDays.Count == 0)
			{
				throw new InvalidOperationException("No collection dates were found on the page.");
			}

			// Iterate through each next rubbish and recycling date, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				// Parse the date (e.g. "Tuesday 3 November 2026")
				var date = DateUtilities.ParseDateExact(rawBinDay.Groups["date"].Value.Trim(), "dddd d MMMM yyyy");

				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, rawBinDay.Groups["service"].Value);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = matchedBinTypes,
				};

				binDays.Add(binDay);
			}

			// The garden waste date is shown separately, and only from February to November
			var rawGardenBinDay = GardenBinDayRegex().Match(clientSideResponse.Content);
			if (rawGardenBinDay.Success)
			{
				var gardenBinDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(rawGardenBinDay.Groups["date"].Value.Trim(), "dddd d MMMM yyyy"),
					Address = address,
					Bins = ProcessingUtilities.GetMatchingBins(_binTypes, "Garden"),
				};

				binDays.Add(gardenBinDay);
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
	/// Creates the client-side request for a page of addresses, carrying forward the addresses from previous
	/// pages (one per line, as "uid|property").
	/// </summary>
	private static ClientSideRequest CreateAddressesRequest(string postcode, int page, string addresses)
	{
		var clientSideRequest = new ClientSideRequest
		{
			RequestId = 1,
			Url = $"https://www.stroud.gov.uk/webservice/getaddress?postcode={postcode}&page={page.ToString(CultureInfo.InvariantCulture)}",
			Method = "GET",
			Options = new ClientSideOptions
			{
				Metadata =
				{
					{ "addresses", addresses },
				},
			},
		};

		return clientSideRequest;
	}
}
