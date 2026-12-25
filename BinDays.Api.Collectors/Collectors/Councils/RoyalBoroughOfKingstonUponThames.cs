namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Royal Borough of Kingston upon Thames.
/// </summary>
internal sealed partial class RoyalBoroughOfKingstonUponThames : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Royal Borough of Kingston upon Thames";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_baseUrl);

	/// <inheritdoc/>
	public override string GovUkId => "kingston-upon-thames";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// Homes with different containers get the same service names, so each key is matched against the service's ID, name and
	/// container picture on the council's page, such as "966 Non-recyclable Refuse (Black wheelie bin)". The brackets are
	/// empty if there is no picture. Service 967 is for flats above shops, which the council asks to use their own black
	/// sacks, although its page pictures the red striped sack used by other homes without wheelie bins.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Non-recyclable Refuse (Black wheelie bin)" ],
		},
		new()
		{
			Name = "General Waste Red Bags",
			Colour = BinColour.Red,
			Keys = [ "966 Non-recyclable Refuse (Red striped sack)" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "General Waste Black Bags",
			Colour = BinColour.Black,
			Keys = [ "967 Non-recyclable Refuse" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Communal General Waste",
			Colour = BinColour.Grey,
			Keys = [ "Non-recyclable Refuse (Grey communal bin)" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Other General Waste",
			Colour = BinColour.Any,
			Keys = [ "968 Non-recyclable Refuse ()" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Plastics, Glass, Cans & Cartons Recycling Box",
			Colour = BinColour.Green,
			Keys = [ "Mixed recycling (Green box)" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Plastics, Glass, Cans & Cartons Recycling",
			Colour = BinColour.Green,
			Keys = [ "Mixed recycling (Green wheelie bin)" ],
		},
		new()
		{
			Name = "Plastics, Glass, Cans & Cartons Recycling Bags",
			Colour = BinColour.Blue,
			Keys = [ "Mixed recycling (Blue striped sack)" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Communal Plastics, Glass, Cans & Cartons Recycling",
			Colour = BinColour.Green,
			Keys = [ "Mixed recycling (Green communal bin)" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Other Recycling",
			Colour = BinColour.Any,
			Keys = [ "972 Mixed recycling ()" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Paper and card (Blue lidded wheelie bin)" ],
		},
		new()
		{
			Name = "Paper & Card Recycling Bags",
			Colour = BinColour.Clear,
			Keys = [ "Paper and card (Clear sack)" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Communal Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Paper and card (Blue lidded grey communal bin)" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "Food waste (Large brown caddy)" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Communal Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "Food waste (Brown wheelie bin)" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden Waste (Green lidded wheelie bin)" ],
		},
		new()
		{
			Name = "Garden Waste Sacks",
			Colour = BinColour.Any,
			Keys = [ "Garden Waste ()" ],
			Type = BinType.Sack,
		},
	];

	/// <summary>
	/// The base URL for the council's waste services.
	/// </summary>
	private const string _baseUrl = "https://waste-services.kingston.gov.uk/waste";

	/// <summary>
	/// The highest request ID to use while waiting for the council's page to finish loading.
	/// </summary>
	private const int _maxRequestId = 50;

	/// <summary>
	/// Regex for the addresses from the address select options.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>\d+)"">(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the collection services from the council's page.
	/// </summary>
	[GeneratedRegex(@"<h3 class=""govuk-heading-m waste-service-name"">\s*(?<service>[^<]+?)\s*</h3>(?<details>.*?)id=""panel-(?<id>\d+)""", RegexOptions.Singleline)]
	private static partial Regex ServiceRegex();

	/// <summary>
	/// Regex for the name of the container picture from a collection service's details.
	/// </summary>
	[GeneratedRegex(@"(?:<title>|<img [^>]*alt="")(?<container>[^<""]+)")]
	private static partial Regex ContainerRegex();

	/// <summary>
	/// Regex for the bin days from the iCal events.
	/// </summary>
	[GeneratedRegex(@"DTSTART;VALUE=DATE:(?<date>\d{8})\r?\nSUMMARY:(?<services>[^\r\n]+) collection\r?\n")]
	private static partial Regex BinDaysRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "postcode", postcode },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _baseUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = requestBody,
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
		// Prepare client-side request for starting the council's lookup, which then runs in the background
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/{address.Uid}",
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the collection dates
		else if (clientSideResponse.RequestId == 1)
		{
			var setCookieHeader = clientSideResponse.Headers["set-cookie"];

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{_baseUrl}/{address.Uid}/calendar.ics",
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "cookie", ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader) },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the services page
		else if (clientSideResponse.RequestId == 2)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateServicesRequest(
					address,
					3,
					clientSideResponse.Options.Metadata["cookie"],
					clientSideResponse.Content
				),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the services page again, as it is still loading
		else if (clientSideResponse.RequestId < _maxRequestId && clientSideResponse.Content.Contains("Loading your bin days"))
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateServicesRequest(
					address,
					clientSideResponse.RequestId + 1,
					clientSideResponse.Options.Metadata["cookie"],
					clientSideResponse.Options.Metadata["calendar"]
				),
			};

			return getBinDaysResponse;
		}
		// Process bin days from responses
		else if (clientSideResponse.RequestId <= _maxRequestId)
		{
			var rawServices = ServiceRegex().Matches(clientSideResponse.Content)!;

			// An address with no collections still gets the heading, but no services
			var serviceCount = clientSideResponse.Content.Split("id=\"panel-").Length - 1;
			if (!clientSideResponse.Content.Contains("Your collections</h2>") || rawServices.Count != serviceCount)
			{
				throw new InvalidOperationException("Unexpected bin collection services page.");
			}

			// Iterate through each service, and get the bins for its container
			var binDays = new List<BinDay>();
			var serviceBins = new Dictionary<string, List<Bin>>();
			foreach (Match rawService in rawServices)
			{
				var service = WebUtility.HtmlDecode(rawService.Groups["service"].Value);
				var details = rawService.Groups["details"].Value;
				var container = ContainerRegex().Match(details).Groups["container"].Value;

				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(
					_binTypes,
					$"{rawService.Groups["id"].Value} {service} ({container})"
				);

				serviceBins.TryAdd(service, []);
				serviceBins[service].AddRange(matchedBinTypes);
			}

			// Long lines in the calendar are folded onto a new line starting with a space
			var calendar = clientSideResponse.Options.Metadata["calendar"].Replace("\r\n ", string.Empty);
			var rawBinDays = BinDaysRegex().Matches(calendar)!;

			// An address with no collections gets a complete calendar with no events, so anything else is an error
			var eventCount = calendar.Split("BEGIN:VEVENT").Length - 1;
			if (!calendar.TrimEnd().EndsWith("END:VCALENDAR", StringComparison.Ordinal) || rawBinDays.Count != eventCount)
			{
				throw new InvalidOperationException("Unexpected bin collection calendar.");
			}

			// Iterate through each bin day, and create a new bin day object
			foreach (Match rawBinDay in rawBinDays)
			{
				// Services collected together can share an event (e.g. "Paper and card/Food waste")
				var services = rawBinDay.Groups["services"].Value.Split('/');
				var date = DateUtilities.ParseDateExact(rawBinDay.Groups["date"].Value, "yyyyMMdd");

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = [.. services.SelectMany(service => serviceBins[service])],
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
	/// Creates the client-side request for getting the services page, which shows a loading message until it is ready.
	/// </summary>
	private static ClientSideRequest CreateServicesRequest(Address address, int requestId, string cookie, string calendar)
	{
		return new ClientSideRequest
		{
			RequestId = requestId,
			Url = $"{_baseUrl}/{address.Uid}?page_loading=1",
			Method = "GET",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "cookie", cookie },
			},
			Options = new ClientSideOptions
			{
				Metadata =
				{
					{ "cookie", cookie },
					{ "calendar", calendar },
				},
			},
		};
	}
}
