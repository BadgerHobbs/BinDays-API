namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Powys County Council.
/// </summary>
internal sealed partial class PowysCountyCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Powys County Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_pageUrl);

	/// <inheritdoc/>
	public override string GovUkId => "powys";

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
			Keys = [ "General Rubbish" ],
		},
		new()
		{
			Name = "Plastic, Cans & Cartons Recycling",
			Colour = BinColour.Red,
			Keys = [ "Recycling and Food Waste" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Paper & Cardboard Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling and Food Waste" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = new("Aqua", "#0C9C84"),
			Keys = [ "Recycling and Food Waste" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Recycling and Food Waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden Waste" ],
		},
	];

	/// <summary>
	/// The URL of the council's bin collection day page.
	/// </summary>
	private const string _pageUrl = "https://en.powys.gov.uk/binday";

	/// <summary>
	/// Regex to parse JSONP responses.
	/// </summary>
	[GeneratedRegex(@"^[^(]+\((?<json>.*)\)\s*$", RegexOptions.Singleline)]
	private static partial Regex JsonpRegex();

	/// <summary>
	/// Regex to capture the hidden form fields identifying the form session.
	/// </summary>
	[GeneratedRegex(@"name=""BINDAYLOOKUP_(?<name>PAGESESSIONID|SESSIONID|NONCE)"" value=""(?<value>[^""]+)""")]
	private static partial Regex HiddenFieldRegex();

	/// <summary>
	/// Regex for each service's card, with its type, title and either its dates or a message.
	/// </summary>
	[GeneratedRegex(@"<div class=""bdl-card bdl-card--(?<type>[a-z]+)"">\s*<div class=""bdl-card__header"">\s*<span[^>]*>[^<]*</span>\s*(?<service>.+?)\s*</div>\s*<div class=""bdl-card__body"">(?<body>.*?)</div>", RegexOptions.Singleline)]
	private static partial Regex CardRegex();

	/// <summary>
	/// Regex for the items listed on a card, with the parts of each collection date (e.g. "Monday 28th December 2026").
	/// </summary>
	[GeneratedRegex(@"<li[^>]*>\s*(?:[A-Za-z]+ (?<day>\d{1,2})(?:st|nd|rd|th) (?<month>[A-Za-z]+ \d{4}))?")]
	private static partial Regex CollectionDateRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var jsonPayload = $$$"""
			{"id":1,"method":"postcodeSearch","params":{"provider":"","postcode":"{{{postcode}}}"}}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"https://en.powys.gov.uk/apiserver/postcode?callback=cb&jsonrpc={Uri.EscapeDataString(jsonPayload)}",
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
			// The council returns an error, rather than an empty list, when a postcode has no addresses
			if (clientSideResponse.Content.Contains("No results found for search criteria", StringComparison.Ordinal))
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			var json = JsonpRegex().Match(clientSideResponse.Content).Groups["json"].Value;

			using var jsonDoc = JsonDocument.Parse(json);

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var addressElement in jsonDoc.RootElement.GetProperty("result").EnumerateArray())
			{
				string[] addressParts =
				[
					addressElement.GetProperty("company").GetString()!.Trim(),
					addressElement.GetProperty("line1").GetString()!.Trim(),
					addressElement.GetProperty("line2").GetString()!.Trim(),
					addressElement.GetProperty("line3").GetString()!.Trim(),
					addressElement.GetProperty("line4").GetString()!.Trim(),
					addressElement.GetProperty("line5").GetString()!.Trim(),
					addressElement.GetProperty("town").GetString()!.Trim(),
				];

				var address = new Address
				{
					Property = string.Join(", ", addressParts.Where(p => !string.IsNullOrWhiteSpace(p))),
					Postcode = postcode,
					// The council's "udprn" field holds the property's UPRN
					Uid = addressElement.GetProperty("udprn").GetString()!,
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
		// Prepare client-side request for a new form session. The "ccp" parameter skips the
		// council's redirect to its cookie prompt, which otherwise happens on every page.
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_pageUrl}?ccp=true",
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for submitting the selected address
		else if (clientSideResponse.RequestId == 1)
		{
			var hiddenFields = HiddenFieldRegex().Matches(clientSideResponse.Content)!.ToDictionary(
				x => x.Groups["name"].Value,
				x => x.Groups["value"].Value
			);

			var pageSessionId = hiddenFields["PAGESESSIONID"];
			var sessionId = hiddenFields["SESSIONID"];
			var nonce = hiddenFields["NONCE"];

			// The address is only shown back on the results page, the UPRN is used to find the collections
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "BINDAYLOOKUP_PAGESESSIONID", pageSessionId },
				{ "BINDAYLOOKUP_SESSIONID", sessionId },
				{ "BINDAYLOOKUP_NONCE", nonce },
				{ "BINDAYLOOKUP_VARIABLES", "e30=" },
				{ "BINDAYLOOKUP_PAGENAME", "ADDRESSLOOKUP" },
				{ "BINDAYLOOKUP_PAGEINSTANCE", "0" },
				{ "BINDAYLOOKUP_ADDRESSLOOKUP_POSTALADDRESS", "-" },
				{ "BINDAYLOOKUP_ADDRESSLOOKUP_UPRN", address.Uid! },
				{ "BINDAYLOOKUP_FORMACTION_NEXT", "BINDAYLOOKUP_ADDRESSLOOKUP_ADDRESSLOOKUPBUTTONS" },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"https://en.powys.gov.uk/apiserver/formsservice/http/processsubmission?pageSessionId={pageSessionId}&fsid={sessionId}&fsn={nonce}",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = requestBody,
				Options = new ClientSideOptions
				{
					FollowRedirects = false,
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for verifying the form session's cookie
		else if (clientSideResponse.RequestId == 2)
		{
			var cookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = clientSideResponse.Headers["location"],
				Method = "GET",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "cookie", cookies },
				},
				Options = new ClientSideOptions
				{
					FollowRedirects = false,
					Metadata =
					{
						{ "cookie", cookies },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the results page
		else if (clientSideResponse.RequestId == 3)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 4,
				Url = $"{clientSideResponse.Headers["location"]}&ccp=true",
				Method = "GET",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "cookie", clientSideResponse.Options.Metadata["cookie"] },
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 4)
		{
			var cards = CardRegex().Matches(clientSideResponse.Content)!;

			// The council always shows at least one card, so none means the lookup failed or the page has changed
			if (cards.Count == 0)
			{
				throw new InvalidOperationException("No service cards were found on the results page.");
			}

			// Iterate through each service's card, and create a new bin day object for each of its dates
			var binDays = new List<BinDay>();
			foreach (Match card in cards)
			{
				var service = WebUtility.HtmlDecode(card.Groups["service"].Value);
				var collectionDates = CollectionDateRegex().Matches(card.Groups["body"].Value)!;

				// Garden and bulky waste cards show a message instead of dates when the address isn't booked in.
				// The refuse and recycling cards are left out altogether when the address has no collections.
				if (collectionDates.Count == 0 && card.Groups["type"].Value is "refuse" or "recycling")
				{
					throw new InvalidOperationException($"No collection dates were found for {service}.");
				}

				foreach (Match collectionDate in collectionDates)
				{
					var binDay = new BinDay
					{
						Date = DateUtilities.ParseDateExact(
							$"{collectionDate.Groups["day"].Value} {collectionDate.Groups["month"].Value}",
							"d MMMM yyyy"
						),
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
