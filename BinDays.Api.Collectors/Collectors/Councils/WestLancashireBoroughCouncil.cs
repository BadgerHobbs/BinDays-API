namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for West Lancashire Borough Council.
/// </summary>
internal sealed partial class WestLancashireBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "West Lancashire Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.westlancs.gov.uk/refuse-recycling.aspx");

	/// <inheritdoc/>
	public override string GovUkId => "west-lancashire";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// The council collects the blue and green bins together, and lists them as "recycling". It doesn't list food waste, which
	/// it collects every week with the grey bin or the blue and green bins.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = [ "refuse" ],
		},
		new()
		{
			Name = "Plastics, Glass & Metals Recycling",
			Colour = BinColour.Blue,
			Keys = [ "recycling" ],
		},
		new()
		{
			Name = "Paper & Cardboard Recycling",
			Colour = BinColour.Green,
			Keys = [ "recycling" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys =
			[
				"refuse",
				"recycling",
			],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "garden waste" ],
		},
	];

	/// <summary>
	/// Regex for the viewstate, viewstate generator and event validation tokens from the hidden inputs.
	/// </summary>
	[GeneratedRegex(@"<input type=""hidden"" name=""(?<name>__(?:VIEWSTATE|VIEWSTATEGENERATOR|EVENTVALIDATION))"" id=""[^""]*"" value=""(?<value>[^""]*)""")]
	private static partial Regex TokenRegex();

	/// <summary>
	/// Regex for the addresses from the search results, with the argument which selects each one.
	/// </summary>
	[GeneratedRegex(@"&#39;(?<argument>SELECT\$\d+)&#39;\)"">(?<address>[^<]+)</a></td><td class=""hiddencol"">[^<]*</td><td>(?<uid>\d+)</td>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the argument which opens the next page of the search results, from the link after the current page number.
	/// </summary>
	[GeneratedRegex(@"<td><span>\d+</span></td><td><a href=""[^""]*&#39;(?<argument>Page\$\d+)&#39;\)"">")]
	private static partial Regex NextPageRegex();

	/// <summary>
	/// Regex for the address and its UPRN from the property details page.
	/// </summary>
	[GeneratedRegex(@"<span id=""ctl00_MainContent_lbH1"">(?<address>[^<]+)</span>.*?<span id=""ctl00_MainContent_lbUPRN"">(?<uid>\d+)</span>", RegexOptions.Singleline)]
	private static partial Regex PropertyRegex();

	/// <summary>
	/// Regex for the services and their next collection from the property details page.
	/// </summary>
	[GeneratedRegex(@"<tr(?<attributes>[^>]*)>\s*<td>\s*<strong>Next (?<service>[^<]+?) collection:\s*</strong>\s*</td>\s*<td>\s*<span[^>]*>\s*(?<collection>[^<]*?)\s*</span>")]
	private static partial Regex BinDaysRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the first page of addresses
		if (clientSideResponse == null)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateSearchRequest(postcode),
			};

			return getAddressesResponse;
		}
		// Process a page of addresses, and prepare client-side request for the next page if there is one
		else if (clientSideResponse.RequestId == 1)
		{
			// Addresses from the earlier pages, as "uid;address" lines
			var rawAddresses = clientSideResponse.Options.Metadata.GetValueOrDefault("addresses", string.Empty);

			// Iterate through each address on this page, and add it to the addresses from the earlier pages
			var pageAddresses = AddressRegex().Matches(clientSideResponse.Content)!;
			foreach (Match pageAddress in pageAddresses)
			{
				rawAddresses += $"{pageAddress.Groups["uid"].Value};{pageAddress.Groups["address"].Value}\n";
			}

			// A postcode with a single address goes straight to the property details page
			var property = PropertyRegex().Match(clientSideResponse.Content);
			if (property.Success)
			{
				rawAddresses += $"{property.Groups["uid"].Value};{property.Groups["address"].Value}\n";
			}

			var hasNoResults = rawAddresses.Length == 0 && clientSideResponse.Content.Contains("No results have been found for your search", StringComparison.Ordinal);
			if (pageAddresses.Count == 0 && !property.Success && !hasNoResults)
			{
				throw new InvalidOperationException("Unexpected address search results.");
			}

			var nextPage = NextPageRegex().Match(clientSideResponse.Content);
			if (nextPage.Success)
			{
				var nextPageRequest = CreateResultsRequest(1, postcode, nextPage.Groups["argument"].Value, clientSideResponse);
				nextPageRequest.Options.Metadata.Add("addresses", rawAddresses);

				var nextPageResponse = new GetAddressesResponse
				{
					NextClientSideRequest = nextPageRequest,
				};

				return nextPageResponse;
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in rawAddresses.Split('\n', StringSplitOptions.RemoveEmptyEntries))
			{
				var parts = rawAddress.Split(';', 2);

				var address = new Address
				{
					Property = WebUtility.HtmlDecode(parts[1]).Trim(),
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
		// Prepare client-side request for getting the first page of addresses, as an address can only be opened from the search
		if (clientSideResponse == null)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateSearchRequest(address.Postcode!),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for opening the address, or for the next page if the address isn't on this one
		else if (clientSideResponse.RequestId == 1 && !PropertyRegex().IsMatch(clientSideResponse.Content))
		{
			var pageAddress = AddressRegex().Matches(clientSideResponse.Content)!.FirstOrDefault(match => match.Groups["uid"].Value == address.Uid);
			var nextPage = NextPageRegex().Match(clientSideResponse.Content);

			if (pageAddress == null && !nextPage.Success)
			{
				throw new InvalidOperationException("Address not found in the search results.");
			}

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateResultsRequest(
					pageAddress == null ? 1 : 2,
					address.Postcode!,
					(pageAddress ?? nextPage).Groups["argument"].Value,
					clientSideResponse
				),
			};

			return getBinDaysResponse;
		}
		// Process bin days from the property details page, which is the first response if the postcode has a single address
		else if (clientSideResponse.RequestId is 1 or 2)
		{
			if (PropertyRegex().Match(clientSideResponse.Content).Groups["uid"].Value != address.Uid)
			{
				throw new InvalidOperationException("Unexpected property details page.");
			}

			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// Every property lists the same services, so a missing or unreadable one is an error
			if (rawBinDays.Count == 0 || rawBinDays.Count != clientSideResponse.Content.Split("<strong>Next ").Length - 1)
			{
				throw new InvalidOperationException("Unexpected bin collection details.");
			}

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value;
				var collection = rawBinDay.Groups["collection"].Value;

				// The council hides garden waste while collections are paused for winter, but the hidden row still has a date
				if (rawBinDay.Groups["attributes"].Value.Contains("display: none", StringComparison.Ordinal) || collection == "Not subscribed")
				{
					continue;
				}

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(collection, "dd/MM/yyyy"),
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
	/// Creates the client-side request for searching for a postcode, which returns the first page of its addresses.
	/// </summary>
	private static ClientSideRequest CreateSearchRequest(string postcode)
	{
		var clientSideRequest = new ClientSideRequest
		{
			RequestId = 1,
			Url = $"https://your.westlancs.gov.uk/yourwestlancs.aspx?address={postcode}",
			Method = "GET",
		};

		return clientSideRequest;
	}

	/// <summary>
	/// Creates the client-side request for opening an address, or another page, from a page of search results.
	/// </summary>
	private static ClientSideRequest CreateResultsRequest(int requestId, string postcode, string argument, ClientSideResponse clientSideResponse)
	{
		// The cookies are only set by the first response, and keep the later requests on the same server
		var cookie = clientSideResponse.Options.Metadata.GetValueOrDefault("cookie")
			?? ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]);

		Dictionary<string, string> formData = new()
		{
			{ "__EVENTTARGET", "ctl00$MainContent$GridView1" },
			{ "__EVENTARGUMENT", argument },
		};

		// Iterate through each token, and add it to the form data
		foreach (Match token in TokenRegex().Matches(clientSideResponse.Content)!)
		{
			formData.Add(token.Groups["name"].Value, token.Groups["value"].Value);
		}

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
			Url = $"https://your.westlancs.gov.uk/yourwestlancs.aspx?address={postcode}",
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
				{ "cookie", cookie },
			},
			Body = ProcessingUtilities.ConvertDictionaryToFormData(formData),
			Options = new ClientSideOptions
			{
				Metadata =
				{
					{ "cookie", cookie },
				},
			},
		};

		return clientSideRequest;
	}
}
