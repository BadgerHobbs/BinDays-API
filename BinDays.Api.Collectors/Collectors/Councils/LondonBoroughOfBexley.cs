namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for London Borough of Bexley.
/// </summary>
internal sealed partial class LondonBoroughOfBexley : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "London Borough of Bexley";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_baseUrl);

	/// <inheritdoc/>
	public override string GovUkId => "bexley";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// Each key is matched against the service's ID, name and contents on the council's page, such as "RES-1100 Communal
	/// Refuse Bin(s) (Non-recyclable waste)". The ID is needed as the council uses that name for wheelie bins too.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Green,
			Keys =
			[
				"Green Wheelie Bin (Non-recyclable waste)",
				"RES-140 Communal Refuse Bin(s)",
				"RES-240 Communal Refuse Bin(s)",
			],
		},
		new()
		{
			Name = "General Waste Sacks",
			Colour = BinColour.Black,
			Keys = [ "Black Sacks (Non-recyclable waste)" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "General Waste Dustbin",
			Colour = BinColour.Any,
			Keys = [ "RES-DBIN Communal Refuse Bin(s)" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Communal General Waste",
			Colour = BinColour.Yellow,
			Keys =
			[
				"RES-660 Communal Refuse Bin(s)",
				"RES-720 Communal Refuse Bin(s)",
				"RES-940 Communal Refuse Bin(s)",
				"RES-1100 Communal Refuse Bin(s)",
				"RES-1280 Communal Refuse Bin(s)",
				"RES-CHAM Communal Refuse Bin(s)",
			],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Plastics, Glass, Cans & Cartons Recycling",
			Colour = BinColour.White,
			Keys = [ "White Lidded Wheelie Bin (Plastics, cans and glass)" ],
		},
		new()
		{
			Name = "Plastics, Glass, Cans & Cartons Recycling Box",
			Colour = BinColour.White,
			Keys = [ "White Recycling Box (Plastics, cans and glass)" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Plastics, Cans & Cartons Recycling",
			Colour = new("Maroon", "#800000"),
			Keys = [ "Maroon Recycling Box (Plastics and cans)" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Black,
			Keys = [ "Black Recycling Box (Glass bottles and jars)" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Communal Plastics, Glass, Cans & Cartons Recycling",
			Colour = BinColour.Grey,
			Keys = [ "White / Silver Recycling Bin (Plastics, cans and glass)" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Communal Plastics & Cans Recycling",
			Colour = BinColour.Grey,
			Keys = [ "White / Silver Recycling Bin (Plastics and cans)" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Communal Glass Recycling",
			Colour = BinColour.Green,
			Keys = [ "Green Recycling Bin (Glass bottles and jars)" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Mixed Recycling Bags",
			Colour = BinColour.Clear,
			Keys = [ "Clear Sacks" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Lidded Wheelie Bin (Paper and card)" ],
		},
		new()
		{
			Name = "Paper & Card Recycling Blue Box",
			Colour = BinColour.Blue,
			Keys = [ "Blue Recycling Box (Paper and card)" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Paper & Card Recycling Green Box",
			Colour = BinColour.Green,
			Keys = [ "Green Recycling Box (Paper and card)" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Communal Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue Recycling Bin (Paper and card)" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "Brown Caddy (Food waste)" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Communal Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "Communal Food Bin (Food waste)" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Brown Wheelie Bin" ],
		},
	];

	/// <summary>
	/// The base URL for the council's waste services.
	/// </summary>
	private const string _baseUrl = "https://waste.bexley.gov.uk/waste";

	/// <summary>
	/// Regex for the addresses from the address select options.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>\d+)"">(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the collection services from the council's page.
	/// </summary>
	[GeneratedRegex(@"<h3 class=""govuk-heading-m waste-service-name"">\s*(?<service>[^<]+?)\s*<(?<details>.*?)id=""panel-(?<id>[^""]+)""", RegexOptions.Singleline)]
	private static partial Regex ServiceRegex();

	/// <summary>
	/// Regex for the contents from a collection service's details.
	/// </summary>
	[GeneratedRegex(@"class=""waste-service-subtitle"">\s*(?<contents>[^<]+?)\s*<")]
	private static partial Regex ContentsRegex();

	/// <summary>
	/// Regex for the next collection date from a collection service's details.
	/// </summary>
	[GeneratedRegex(@"Next collection</dt>\s*<dd[^>]*>\s*(?<date>[A-Z][a-z]+ \d{1,2} [A-Z][a-z]+ \d{4})")]
	private static partial Regex NextCollectionRegex();

	/// <summary>
	/// Regex for the bin days from the iCal events, without the contents in brackets after the service name.
	/// </summary>
	[GeneratedRegex(@"DTSTART;VALUE=DATE:(?<date>\d{8})\r?\nSUMMARY:(?<service>[^\r\n]+?)(?: \([^()\r\n]+\))?\r?\n")]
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
		// Prepare client-side request for getting the services page (only a POST waits for the page to finish loading)
		if (clientSideResponse == null)
		{
			// The council's site rejects a POST with an empty body
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "page_loading", "0" },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/{address.Uid}",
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
		// Prepare client-side request for getting the collection dates
		else if (clientSideResponse.RequestId == 1)
		{
			var setCookieHeader = clientSideResponse.Headers["set-cookie"];

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{_baseUrl}/{address.Uid}/calendar.ics",
				Method = "GET",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "cookie", ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader) },
				},
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "servicesPage", clientSideResponse.Content },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from responses
		else if (clientSideResponse.RequestId == 2)
		{
			var servicesPage = clientSideResponse.Options.Metadata["servicesPage"];
			var rawServices = ServiceRegex().Matches(servicesPage)!;

			// An address with no collections still gets the heading, but no services
			var serviceCount = servicesPage.Split("id=\"panel-").Length - 1;
			if (!servicesPage.Contains("Your collections</h2>") || rawServices.Count != serviceCount)
			{
				throw new InvalidOperationException("Unexpected bin collection services page.");
			}

			// Iterate through each service, and get the bins for its container
			var binDays = new List<BinDay>();
			var serviceBins = new Dictionary<string, IReadOnlyCollection<Bin>>();
			foreach (Match rawService in rawServices)
			{
				var service = WebUtility.HtmlDecode(rawService.Groups["service"].Value);
				var details = rawService.Groups["details"].Value;
				var contents = ContentsRegex().Match(details).Groups["contents"].Value;

				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(
					_binTypes,
					$"{rawService.Groups["id"].Value} {service} ({contents})"
				);

				serviceBins[service] = matchedBinTypes;

				// The calendar leaves out a service if the council's rounds for the address don't match it
				var rawNextCollection = NextCollectionRegex().Match(details);
				if (rawNextCollection.Success)
				{
					var binDay = new BinDay
					{
						Date = DateUtilities.ParseDateExact(rawNextCollection.Groups["date"].Value, "dddd d MMMM yyyy"),
						Address = address,
						Bins = matchedBinTypes,
					};

					binDays.Add(binDay);
				}
			}

			// Long lines in the calendar are folded onto a new line starting with a space
			var calendar = clientSideResponse.Content.Replace("\r\n ", string.Empty);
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
				var date = DateUtilities.ParseDateExact(rawBinDay.Groups["date"].Value, "yyyyMMdd");

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = serviceBins[rawBinDay.Groups["service"].Value],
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
