namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Ceredigion County Council.
/// </summary>
internal sealed partial class CeredigionCountyCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Ceredigion County Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new($"{_formBaseUrl}/ufsmain?formid=REFUSE_ROUTES");

	/// <inheritdoc/>
	public override string GovUkId => "ceredigion";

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
			Keys = [ "Non-Recyclable Waste" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Clear,
			Keys = [ "Clear Recycling Bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Glass Bottles & Jars",
			Colour = BinColour.Black,
			Keys = [ "Glass Bottles and Jars" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food Waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Absorbent Hygiene Products",
			Colour = BinColour.Purple,
			Keys = [ "Absorbent Hygiene" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Any,
			Keys = [ "Garden Waste" ],
			Type = BinType.Bag,
		},
	];

	/// <summary>
	/// The base URL of the council's forms.
	/// </summary>
	private const string _formBaseUrl = "https://forms.ceredigion.gov.uk/ebase";

	/// <summary>
	/// Regex for the form session id from the redirect that starts the form.
	/// </summary>
	[GeneratedRegex(@"ebz=(?<sessionId>[^&]+)")]
	private static partial Regex SessionIdRegex();

	/// <summary>
	/// Regex for the addresses, and their positions in the list, from the search results.
	/// </summary>
	[GeneratedRegex(@"<option[^>]*\svalue=""(?<index>\d+)""[^>]*>(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for each next collection date, and the content listing what is collected on it.
	/// </summary>
	[GeneratedRegex(@"<strong>Next collection:</strong>(?<date>[^<]+)</span>(?<content>.*?)(?=<strong>Next collection:</strong>|\z)", RegexOptions.Singleline)]
	private static partial Regex CollectionRegex();

	/// <summary>
	/// Regex for the services collected on a date, each of which is shown with an image.
	/// </summary>
	[GeneratedRegex(@"waste_image[^>]*>\s*<img[^>]*>\s*<div[^>]*>\s*<span[^>]*>(?<service>[^<]+)</span>")]
	private static partial Regex ServiceRegex();

	/// <summary>
	/// Regex for the cells of the service disruptions table, which is only shown when the address's route is affected.
	/// </summary>
	[GeneratedRegex(@"<td[^>]*\sdata-eb-colheader=""(?<heading>[^""]+)""[^>]*>(?<content>.*?)</td>", RegexOptions.Singleline)]
	private static partial Regex DisruptionCellRegex();

	/// <summary>
	/// Regex for the dates in a service disruption (e.g. "29th December 2026").
	/// </summary>
	[GeneratedRegex(@"\b\d{1,2}(st|nd|rd|th) (January|February|March|April|May|June|July|August|September|October|November|December) \d{4}\b")]
	private static partial Regex DisruptionDateRegex();

	/// <summary>
	/// Regex for the ordinal suffixes in dates.
	/// </summary>
	[GeneratedRegex(@"(?<=\d)(st|nd|rd|th)")]
	private static partial Regex OrdinalSuffixRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for starting the form
		if (clientSideResponse == null)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateStartRequest(),
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting addresses
		else if (clientSideResponse.RequestId == 1)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateSearchRequest(clientSideResponse, postcode),
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 2)
		{
			if (clientSideResponse.Content.Contains("No address found", StringComparison.Ordinal))
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			if (rawAddresses.Count == 0)
			{
				throw new InvalidOperationException("Unexpected address search page.");
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var property = WebUtility.HtmlDecode(rawAddress.Groups["address"].Value).Trim();

				// The form only identifies addresses by their position in the list, which changes when one is added or
				// removed, so the address itself is the uid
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
		// Prepare client-side request for starting the form
		if (clientSideResponse == null)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateStartRequest(),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting addresses, to find the address's current position in the list
		else if (clientSideResponse.RequestId == 1)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateSearchRequest(clientSideResponse, address.Postcode!),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for selecting the address
		else if (clientSideResponse.RequestId == 2)
		{
			var rawAddress = AddressRegex().Matches(clientSideResponse.Content)!.FirstOrDefault(
				rawAddress => WebUtility.HtmlDecode(rawAddress.Groups["address"].Value).Trim() == address.Uid!
			) ?? throw new InvalidOperationException("The address is not in the council's search results.");

			var clientSideRequest = CreateFormRequest(
				3,
				clientSideResponse.Options.Metadata["cookie"],
				clientSideResponse.Options.Metadata["sessionId"],
				new()
				{
					{ "CTRL:FAoCdSOy:_:A", rawAddress.Groups["index"].Value },
					{ "CTRL:FAoCdSOy:_:B.h", "X" },
					{ "HID:inputs", "ICTRL:FAoCdSOy:_:A,FCTRL:FAoCdSOy:_:B.h" },
				},
				// The redirect only shows the selected address
				followRedirects: false
			);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 3)
		{
			var clientSideRequest = CreateFormRequest(
				4,
				clientSideResponse.Options.Metadata["cookie"],
				clientSideResponse.Options.Metadata["sessionId"],
				new()
				{
					{ "CTRL:2SZqK9ha:_", "Next" },
					{ "HID:inputs", "ACTRL:2SZqK9ha:_" },
				}
			);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 4)
		{
			if (clientSideResponse.Content.Contains("We are unable to find any collection dates for this address", StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var rawCollections = CollectionRegex().Matches(clientSideResponse.Content)!;

			if (rawCollections.Count == 0)
			{
				throw new InvalidOperationException("Unexpected collections page.");
			}

			// Iterate through each collection date
			var binDays = new List<BinDay>();
			foreach (Match rawCollection in rawCollections)
			{
				// Parse the date (e.g. "Wednesday 30th December")
				var date = DateUtilities.ParseDateInferringYear(
					OrdinalSuffixRegex().Replace(rawCollection.Groups["date"].Value.Trim(), ""),
					"dddd d MMMM"
				);

				var rawServices = ServiceRegex().Matches(rawCollection.Groups["content"].Value)!;

				if (rawServices.Count == 0)
				{
					throw new InvalidOperationException("Collection date has no services.");
				}

				// Iterate through each service, and create a new bin day object
				foreach (Match rawService in rawServices)
				{
					var service = WebUtility.HtmlDecode(rawService.Groups["service"].Value).Trim();

					var binDay = new BinDay
					{
						Date = date,
						Address = address,
						Bins = ProcessingUtilities.GetMatchingBins(_binTypes, service),
					};

					binDays.Add(binDay);
				}
			}

			// Iterate through each cell of the disruptions table, and add it to the notice as a line of text
			var disruptionLines = new List<string>();
			foreach (Match rawCell in DisruptionCellRegex().Matches(clientSideResponse.Content)!)
			{
				var heading = rawCell.Groups["heading"].Value;
				var line = $"{heading}: {NoticeUtilities.ConvertHtmlToText(rawCell.Groups["content"].Value)}<br>";

				// Each disruption starts with its date
				disruptionLines.Add(heading == "Date" ? $"<p>{line}" : line);
			}

			// The notice applies until the last date the council states in it
			var disruptions = string.Concat(disruptionLines);
			var disruptionDates = DisruptionDateRegex().Matches(disruptions)!.Select(
				rawDate => DateUtilities.ParseDateExact(OrdinalSuffixRegex().Replace(rawDate.Value, ""), "d MMMM yyyy")
			).ToList();

			var notice = disruptionDates.Count == 0
				? null
				: NoticeUtilities.CreateNotice(
					$"Waste Collection Service Disruptions{disruptions}",
					new("https://www.ceredigion.gov.uk/resident/bins-recycling/recycling-bin-collection-dates/waste-collection-updates/"),
					disruptionDates.Max()
				);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays),
				Notices = notice == null ? null : [notice],
			};

			return getBinDaysResponse;
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// Creates the client-side request for starting the form, whose redirect gives the session.
	/// </summary>
	private static ClientSideRequest CreateStartRequest()
	{
		var clientSideRequest = new ClientSideRequest
		{
			RequestId = 1,
			Url = $"{_formBaseUrl}/ufsmain?formid=REFUSE_ROUTES",
			Method = "GET",
			Options = new ClientSideOptions
			{
				FollowRedirects = false,
			},
		};

		return clientSideRequest;
	}

	/// <summary>
	/// Creates the client-side request for searching for a postcode, from the response to starting the form.
	/// </summary>
	private static ClientSideRequest CreateSearchRequest(ClientSideResponse clientSideResponse, string postcode)
	{
		var clientSideRequest = CreateFormRequest(
			2,
			ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]),
			SessionIdRegex().Match(clientSideResponse.Headers["location"]).Groups["sessionId"].Value,
			new()
			{
				{ "CTRL:LqOyNSK3:_:A", postcode },
				{ "CTRL:65qHt59l:_", "Find Address" },
				{ "HID:inputs", "ICTRL:LqOyNSK3:_:A,ACTRL:65qHt59l:_" },
			}
		);

		return clientSideRequest;
	}

	/// <summary>
	/// Creates a client-side request for submitting a page of the form.
	/// </summary>
	private static ClientSideRequest CreateFormRequest(
		int requestId,
		string cookie,
		string sessionId,
		Dictionary<string, string> fields,
		bool followRedirects = true)
	{
		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
			Url = $"{_formBaseUrl}/REFUSE_ROUTES.eb?ebz={sessionId}",
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
				{ "cookie", cookie },
			},
			Body = ProcessingUtilities.ConvertDictionaryToFormData(new(fields)
			{
				{ "formid", "/Forms/REFUSE_ROUTES" },
				{ "ebs", sessionId },
			}),
			Options = new ClientSideOptions
			{
				FollowRedirects = followRedirects,
				Metadata =
				{
					{ "cookie", cookie },
					{ "sessionId", sessionId },
				},
			},
		};

		return clientSideRequest;
	}
}
