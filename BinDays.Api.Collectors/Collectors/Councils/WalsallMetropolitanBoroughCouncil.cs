namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Walsall Metropolitan Borough Council.
/// </summary>
internal sealed partial class WalsallMetropolitanBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Walsall Metropolitan Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://go.walsall.gov.uk/bins/check-your-bin-collection-dates");

	/// <inheritdoc/>
	public override string GovUkId => "walsall";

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
			Colour = BinColour.Grey,
			Keys = [ "grey bin (general waste)" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Green,
			Keys = [ "green bin (recycling)" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ _gardenWasteKey ],
		},
	];

	/// <summary>
	/// The council's label for the garden waste service.
	/// </summary>
	private const string _gardenWasteKey = "brown bin (garden waste)";

	/// <summary>
	/// Regex for the addresses from the property list. Entries without a UPRN (e.g. "WALSALL  B43 7AJ")
	/// are not matched, as the council has no collections page for them.
	/// </summary>
	[GeneratedRegex(@"<a[^>]*href=""/BinCollections/GetBins\?uprn=(?<uid>\d+)""[^>]*>(?<address>[^<]+)</a>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the links to each bin's collection dates.
	/// </summary>
	[GeneratedRegex(@"<a[^>]*href=""(?<url>/BinCollections/Details[^""]+)""[^>]*>(?<service>[^<]+)</a>")]
	private static partial Regex CollectionRegex();

	/// <summary>
	/// Regex for the collection dates in a bin's schedule.
	/// </summary>
	[GeneratedRegex(@"<td>\s*(?<date>\d{2}/\d{2}/\d{4})\s*</td>")]
	private static partial Regex DateRegex();

	/// <summary>
	/// Regex for matching whitespace.
	/// </summary>
	[GeneratedRegex(@"\s+")]
	private static partial Regex WhitespaceRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://cag.walsall.gov.uk/BinCollections/GetPremises",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "postcode", postcode },
				}),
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
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var property = WebUtility.HtmlDecode(rawAddress.Groups["address"].Value);

				var address = new Address
				{
					Property = WhitespaceRegex().Replace(property, " ").Trim(),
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
		// Prepare client-side request for getting the address's bins
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"https://cag.walsall.gov.uk/BinCollections/GetBins?uprn={address.Uid}",
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process the address's bins, and prepare client-side request for the first bin's dates
		else if (clientSideResponse.RequestId == 1)
		{
			var rawCollections = CollectionRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each bin, and store its url and service (format: "url;service")
			var collections = new List<string>();
			foreach (Match rawCollection in rawCollections)
			{
				var url = WebUtility.HtmlDecode(rawCollection.Groups["url"].Value);
				var service = WebUtility.HtmlDecode(rawCollection.Groups["service"].Value).Trim();

				collections.Add($"{url};{service}");
			}

			// Addresses without council collections have no bins listed
			if (collections.Count == 0)
			{
				var emptyBinDaysResponse = new GetBinDaysResponse
				{
					BinDays = [],
				};

				return emptyBinDaysResponse;
			}

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateDatesRequest(2, collections, []),
			};

			return getBinDaysResponse;
		}
		// Process a bin's dates, and either prepare client-side request for the next bin or return bin days
		else if (clientSideResponse.RequestId >= 2)
		{
			var metadata = clientSideResponse.Options.Metadata;
			var collections = metadata["collections"].Split('|');
			var service = collections[0].Split(';', 2)[1];

			// The council's garden waste page returns a server error outside the garden waste season, when it
			// has no dates. Any other failure must not be mistaken for a bin without collections.
			var isGardenWasteWithoutDates = clientSideResponse.StatusCode == 500
				&& service.Contains(_gardenWasteKey, StringComparison.OrdinalIgnoreCase);

			if (!clientSideResponse.IsSuccessStatusCode && !isGardenWasteWithoutDates)
			{
				throw new InvalidOperationException(
					$"Collection dates request for \"{service}\" failed with status code {clientSideResponse.StatusCode}."
				);
			}

			// Iterate through each date, and add it to those already found (format: "date;service")
			var datedServices = new List<string>(metadata["datedServices"].Split('|', StringSplitOptions.RemoveEmptyEntries));
			foreach (Match rawDate in DateRegex().Matches(clientSideResponse.Content)!)
			{
				datedServices.Add($"{rawDate.Groups["date"].Value};{service}");
			}

			// Prepare client-side request for the next bin's dates
			if (collections.Length > 1)
			{
				var nextBinResponse = new GetBinDaysResponse
				{
					NextClientSideRequest = CreateDatesRequest(
						clientSideResponse.RequestId + 1,
						collections[1..],
						datedServices
					),
				};

				return nextBinResponse;
			}

			// Iterate through each dated service, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var datedService in datedServices)
			{
				var parts = datedService.Split(';', 2);

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(parts[0], "dd/MM/yyyy"),
					Address = address,
					Bins = ProcessingUtilities.GetMatchingBins(_binTypes, parts[1]),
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
	/// Creates the client-side request for the dates of the first of the given bins, carrying forward the
	/// bins still to be fetched and the dates already found.
	/// </summary>
	private static ClientSideRequest CreateDatesRequest(
		int requestId,
		IReadOnlyList<string> collections,
		IReadOnlyList<string> datedServices)
	{
		return new ClientSideRequest
		{
			RequestId = requestId,
			Url = $"https://cag.walsall.gov.uk{collections[0].Split(';', 2)[0]}",
			Method = "GET",
			Options = new ClientSideOptions
			{
				Metadata =
				{
					{ "collections", string.Join('|', collections) },
					{ "datedServices", string.Join('|', datedServices) },
				},
			},
		};
	}
}
