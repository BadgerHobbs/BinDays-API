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
/// Collector implementation for East Staffordshire Borough Council.
/// </summary>
internal sealed partial class EastStaffordshireBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "East Staffordshire Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_collectionDatesUrl);

	/// <inheritdoc/>
	public override string GovUkId => "east-staffordshire";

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
			Keys = [ "Grey Bin" ],
		},
		new()
		{
			Name = "Glass, Cans & Plastics Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Bin" ],
		},
		new()
		{
			Name = "Paper & Cardboard Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Weekly Food Waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Brown Bin" ],
		},
	];

	/// <summary>
	/// The URL of the council's collection dates page, which hosts the postcode search and the page of each address.
	/// </summary>
	private const string _collectionDatesUrl = "https://www.eaststaffsbc.gov.uk/bins-rubbish-recycling/collection-dates";

	/// <summary>
	/// Regex for the addresses from the postcode search results.
	/// </summary>
	[GeneratedRegex(@"<a href=""/bins-rubbish-recycling/collection-dates/(?<uid>\d+)"">(?<address>[^<]+)</a>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the number of the next page of the postcode search results.
	/// </summary>
	[GeneratedRegex(@"page=(?<page>\d+)""[^>]*rel=""next""")]
	private static partial Regex NextPageRegex();

	/// <summary>
	/// Regex for each collection date (e.g. "Thursday, 24th December"), and the content listing its containers.
	/// </summary>
	[GeneratedRegex(@"(?:</span>|<li>)\s*(?<date>[A-Z][a-z]+day, \d{1,2}(?:st|nd|rd|th) [A-Z][a-z]+)(?<containers>.*?)(?=<li>\s*[A-Z][a-z]+day, \d|<p>|$)", RegexOptions.Singleline)]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// Regex for the containers of a collection date.
	/// </summary>
	[GeneratedRegex(@"field--name-name[^>]*>(?<service>[^<]+)</div>")]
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
				Url = $"{_collectionDatesUrl}?postal_code={postcode}",
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "addresses", string.Empty },
					},
				},
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Process addresses from response, following pagination as required
		else if (clientSideResponse.RequestId == 1)
		{
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			if (rawAddresses.Count == 0)
			{
				// The council shows no message when nothing is found, so check that the page searched for the postcode
				if (clientSideResponse.Content.Contains($"name=\"postal_code\" value=\"{postcode}\"", StringComparison.Ordinal))
				{
					throw new AddressesNotFoundException(GovUkId, postcode);
				}

				throw new InvalidOperationException("Unexpected address search response.");
			}

			// Restore the addresses accumulated from previous pages, each in the format "uid;address"
			var foundAddresses = new List<string>(
				clientSideResponse.Options.Metadata["addresses"].Split('\n', StringSplitOptions.RemoveEmptyEntries)
			);

			// Iterate through each address, and add it to the accumulated addresses
			foreach (Match rawAddress in rawAddresses)
			{
				// Collapse the extra spaces left where an address has no building name or number
				var property = string.Join(
					' ',
					WebUtility.HtmlDecode(rawAddress.Groups["address"].Value).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
				);

				foundAddresses.Add($"{rawAddress.Groups["uid"].Value};{property}");
			}

			// Request the next page of results if there is one
			var nextPage = NextPageRegex().Match(clientSideResponse.Content);
			if (nextPage.Success)
			{
				var clientSideRequest = new ClientSideRequest
				{
					RequestId = 1,
					Url = $"{_collectionDatesUrl}?postal_code={postcode}&page={nextPage.Groups["page"].Value}",
					Method = "GET",
					Options = new ClientSideOptions
					{
						Metadata =
						{
							{ "addresses", string.Join('\n', foundAddresses) },
						},
					},
				};

				var nextPageResponse = new GetAddressesResponse
				{
					NextClientSideRequest = clientSideRequest,
				};

				return nextPageResponse;
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var foundAddress in foundAddresses)
			{
				var parts = foundAddress.Split(';', 2);

				var address = new Address
				{
					Property = parts[1],
					Postcode = postcode,
					Uid = parts[0],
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
				Url = $"{_collectionDatesUrl}/{address.Uid}",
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
			if (!clientSideResponse.Content.Contains("<div class=\"bin_collections\">", StringComparison.Ordinal))
			{
				throw new InvalidOperationException("Unexpected collection dates page.");
			}

			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			if (rawBinDays.Count == 0)
			{
				// The address has a page, but no containers are listed on it
				if (!clientSideResponse.Content.Contains("class=\"containers\"", StringComparison.Ordinal))
				{
					throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
				}

				throw new InvalidOperationException("No collection dates found on the collection dates page.");
			}

			// Iterate through each collection date, and create a bin day object for each of its containers
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var dateString = OrdinalSuffixRegex().Replace(rawBinDay.Groups["date"].Value, string.Empty);
				var date = DateUtilities.ParseDateInferringYear(dateString, "dddd, d MMMM");

				var rawServices = ServiceRegex().Matches(rawBinDay.Groups["containers"].Value)!;

				if (rawServices.Count == 0)
				{
					throw new InvalidOperationException($"No containers found for collection date: {dateString}.");
				}

				// Iterate through each container, and create a new bin day object
				foreach (Match rawService in rawServices)
				{
					var service = rawService.Groups["service"].Value.Trim();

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
