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
/// Collector implementation for Chelmsford City Council.
/// </summary>
internal sealed partial class ChelmsfordCityCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Chelmsford City Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_collectionDayUrl);

	/// <inheritdoc/>
	public override string GovUkId => "chelmsford";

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
			Keys = [ "black bin" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "food waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Glass, Cans & Foil Recycling",
			Colour = BinColour.Green,
			Keys = [ "green box" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Cardboard Recycling",
			Colour = BinColour.White,
			Keys = [ "card sack" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Paper Recycling",
			Colour = BinColour.White,
			Keys = [ "paper sack" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Plastics & Cartons Recycling",
			Colour = BinColour.Clear,
			Keys = [ "plastic and cartons bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "brown bin" ],
		},
	];

	/// <summary>
	/// The URL of the council's collection day page, which hosts the property search.
	/// </summary>
	private const string _collectionDayUrl = "https://www.chelmsford.gov.uk/bins-and-recycling/check-your-kerbside-collection-day/";

	/// <summary>
	/// The name of the search field on the council's collection day page.
	/// </summary>
	private const string _keywordField = "14532_keyword";

	/// <summary>
	/// Regex for the properties, and their collection round details, from the search results table.
	/// </summary>
	[GeneratedRegex(@"<tr>\s*<td>(?<address>[^<]+)</td>\s*<td>(?<waste>.*?)</td>\s*</tr>", RegexOptions.Singleline)]
	private static partial Regex PropertyRegex();

	/// <summary>
	/// Regex for the number of the next page of search results.
	/// </summary>
	[GeneratedRegex(@"data-page=""(?<page>\d+)""[^>]*>\s*Next\s*</a>")]
	private static partial Regex NextPageRegex();

	/// <summary>
	/// Regex for the URL of a property's collection calendar page.
	/// </summary>
	[GeneratedRegex(@"href=""(?<url>https://www\.chelmsford\.gov\.uk/[^""]+-collection-calendar/)""")]
	private static partial Regex CalendarUrlRegex();

	/// <summary>
	/// Regex for each month of the collection calendar.
	/// </summary>
	[GeneratedRegex(@"<h2[^>]*>\s*[A-Za-z]+\s+(?<year>\d{4})\s*</h2>(?<collections>.*?)(?=<h2|</div>)", RegexOptions.Singleline)]
	private static partial Regex MonthRegex();

	/// <summary>
	/// Regex for each list item within a month of the collection calendar.
	/// </summary>
	[GeneratedRegex(@"<li[^>]*>(?<collection>.*?)</li>", RegexOptions.Singleline)]
	private static partial Regex ListItemRegex();

	/// <summary>
	/// Regex for the date and services of a collection (e.g. "Tuesday 5 January: food waste, black bin").
	/// </summary>
	[GeneratedRegex(@"(?<day>\d{1,2})\s+(?<month>[A-Za-z]+)\s*:\s*(?<services>[^<]+)")]
	private static partial Regex CollectionRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateSearchRequest(postcode, "1", string.Empty),
			};

			return getAddressesResponse;
		}
		// Process addresses from response, following pagination as required
		else if (clientSideResponse.RequestId == 1)
		{
			var rawAddresses = PropertyRegex().Matches(clientSideResponse.Content)!;

			if (rawAddresses.Count == 0)
			{
				// The page shows the same message before a search, so check that it searched for the postcode
				if (clientSideResponse.Content.Contains("Nothing selected yet or no results.", StringComparison.Ordinal)
					&& clientSideResponse.Content.Contains($"name=\"{_keywordField}\" value=\"{postcode}\"", StringComparison.Ordinal))
				{
					throw new AddressesNotFoundException(GovUkId, postcode);
				}

				throw new InvalidOperationException("Unexpected property search response.");
			}

			// Restore the addresses accumulated from previous pages
			var properties = new List<string>(
				clientSideResponse.Options.Metadata["properties"].Split('\n', StringSplitOptions.RemoveEmptyEntries)
			);

			// Iterate through each address, and add it to the accumulated addresses
			foreach (Match rawAddress in rawAddresses)
			{
				properties.Add(WebUtility.HtmlDecode(rawAddress.Groups["address"].Value).Trim());
			}

			// Request the next page of results if there is one
			var nextPage = NextPageRegex().Match(clientSideResponse.Content);
			if (nextPage.Success)
			{
				var nextPageResponse = new GetAddressesResponse
				{
					NextClientSideRequest = CreateSearchRequest(postcode, nextPage.Groups["page"].Value, string.Join('\n', properties)),
				};

				return nextPageResponse;
			}

			// Iterate through each property, and create a new address object
			var addresses = new List<Address>();
			foreach (var property in properties)
			{
				// The council gives properties no identifier, so the full address is used to find them again
				var address = new Address
				{
					Property = property,
					Postcode = postcode,
					Uid = property,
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
		// Prepare client-side request for getting the property's collection round. This is looked up each
		// time, as the council moves properties between rounds and an outdated round gives the wrong dates.
		if (clientSideResponse == null)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateSearchRequest(address.Uid!, "1", string.Empty),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the collection calendar
		else if (clientSideResponse.RequestId == 1)
		{
			var rawProperties = PropertyRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each property, and find the exact address (the search also returns partial matches)
			string? waste = null;
			foreach (Match rawProperty in rawProperties)
			{
				if (WebUtility.HtmlDecode(rawProperty.Groups["address"].Value).Trim() == address.Uid)
				{
					waste = rawProperty.Groups["waste"].Value;
					break;
				}
			}

			if (waste == null)
			{
				var nextPage = NextPageRegex().Match(clientSideResponse.Content);
				if (!nextPage.Success)
				{
					throw new InvalidOperationException("Address not found in the property search results.");
				}

				var nextPageResponse = new GetBinDaysResponse
				{
					NextClientSideRequest = CreateSearchRequest(address.Uid!, nextPage.Groups["page"].Value, string.Empty),
				};

				return nextPageResponse;
			}

			// Shown for properties without a kerbside collection round, such as flats with communal bins
			if (waste.Contains("unable to display the Recycling and Waste collections for this property", StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var calendarUrl = CalendarUrlRegex().Match(waste);
			if (!calendarUrl.Success)
			{
				throw new InvalidOperationException("Collection calendar not found for the property.");
			}

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = calendarUrl.Groups["url"].Value,
				Method = "GET",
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
			var rawMonths = MonthRegex().Matches(WebUtility.HtmlDecode(clientSideResponse.Content))!;

			// Iterate through each month, and each collection in it, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawMonth in rawMonths)
			{
				foreach (Match listItem in ListItemRegex().Matches(rawMonth.Groups["collections"].Value)!)
				{
					var collection = CollectionRegex().Match(listItem.Groups["collection"].Value);

					// The weekday is ignored, as the council's calendars sometimes show the wrong one for the date
					var date = DateUtilities.ParseDateExact(
						$"{collection.Groups["day"].Value} {collection.Groups["month"].Value} {rawMonth.Groups["year"].Value}",
						"d MMMM yyyy"
					);

					// Iterate through each service, and add its bins
					var bins = new List<Bin>();
					foreach (var service in collection.Groups["services"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
					{
						bins.AddRange(ProcessingUtilities.GetMatchingBins(_binTypes, service));
					}

					var binDay = new BinDay
					{
						Date = date,
						Address = address,
						Bins = [.. bins],
					};

					binDays.Add(binDay);
				}
			}

			if (binDays.Count == 0)
			{
				throw new InvalidOperationException("No collections found in the collection calendar.");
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
	/// Creates the client-side request for a page of property search results, carrying forward the
	/// properties found on previous pages (one per line).
	/// </summary>
	private static ClientSideRequest CreateSearchRequest(string keyword, string page, string properties)
	{
		var clientSideRequest = new ClientSideRequest
		{
			RequestId = 1,
			// Addresses can contain characters such as "&", so the keyword has to be encoded
			Url = $"{_collectionDayUrl}?{_keywordField}={Uri.EscapeDataString(keyword)}&14532_page={page}",
			Method = "GET",
			Options = new ClientSideOptions
			{
				Metadata =
				{
					{ "properties", properties },
				},
			},
		};

		return clientSideRequest;
	}
}
