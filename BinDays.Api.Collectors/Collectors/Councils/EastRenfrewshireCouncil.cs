namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for East Renfrewshire Council.
/// </summary>
internal sealed partial class EastRenfrewshireCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "East Renfrewshire Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_formUrl);

	/// <inheritdoc/>
	public override string GovUkId => "east-renfrewshire";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The page with the council's bin collection search form.
	/// </summary>
	private const string _formUrl = "https://www.eastrenfrewshire.gov.uk/bin-days";

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = [ "Grey" ],
		},
		new()
		{
			Name = "Plastic, Cans & Glass Recycling",
			Colour = BinColour.Green,
			Keys = [ "Green" ],
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue" ],
		},
		new()
		{
			Name = "Food & Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Brown" ],
		},
	];

	/// <summary>
	/// Regex for the form's page session id.
	/// </summary>
	[GeneratedRegex(@"name=""BINDAYSV2_PAGESESSIONID""\s+value=""(?<value>[^""]+)""")]
	private static partial Regex PageSessionIdRegex();

	/// <summary>
	/// Regex for the form's session id.
	/// </summary>
	[GeneratedRegex(@"name=""BINDAYSV2_SESSIONID""\s+value=""(?<value>[^""]+)""")]
	private static partial Regex SessionIdRegex();

	/// <summary>
	/// Regex for the form's nonce, which changes on every page.
	/// </summary>
	[GeneratedRegex(@"name=""BINDAYSV2_NONCE""\s+value=""(?<value>[^""]+)""")]
	private static partial Regex NonceRegex();

	/// <summary>
	/// Regex for the addresses from the options elements.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>\d+)""[^>]*>(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the message shown when a postcode has no addresses.
	/// </summary>
	[GeneratedRegex(@"No addresses found for ")]
	private static partial Regex NoAddressesRegex();

	/// <summary>
	/// Regex for the date and bins of each row in the collections table.
	/// </summary>
	[GeneratedRegex(@"<tr>\s*<td>(?<date>\d{2}/\d{2}/\d{4})</td>\s*<td>[^<]*</td>\s*<td>(?<bins>.*?)</td>\s*</tr>", RegexOptions.Singleline)]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// Regex for each bin's label, which follows its icon.
	/// </summary>
	[GeneratedRegex(@"<img[^>]*>\s*(?<service>[^<]+)")]
	private static partial Regex ServiceRegex();

	/// <summary>
	/// Regex for the message shown when an address has no household collections.
	/// </summary>
	[GeneratedRegex(@"This is not a residential address")]
	private static partial Regex NoCollectionsRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side requests for searching for the postcode
		if (clientSideResponse == null || clientSideResponse.RequestId is 1 or 2)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateSearchRequest(postcode, clientSideResponse),
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 3)
		{
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			if (rawAddresses.Count == 0)
			{
				if (NoAddressesRegex().IsMatch(clientSideResponse.Content))
				{
					throw new AddressesNotFoundException(GovUkId, postcode);
				}

				throw new InvalidOperationException("No addresses were found on the page.");
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var address = new Address
				{
					Property = rawAddress.Groups["address"].Value.Trim(),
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
		// Prepare client-side requests for searching for the postcode, as an address can only be selected afterwards
		if (clientSideResponse == null || clientSideResponse.RequestId is 1 or 2)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateSearchRequest(address.Postcode!, clientSideResponse),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for selecting the address
		else if (clientSideResponse.RequestId == 3)
		{
			var clientSideRequest = CreateFormRequest(4, clientSideResponse, new()
			{
				{ "BINDAYSV2_PAGENAME", "PAGE2" },
				{ "BINDAYSV2_PAGE2_UPRN", address.Uid! },
				{ "BINDAYSV2_FORMACTION_NEXT", "BINDAYSV2_PAGE2_FIELD294" },
			}, clientSideResponse.Options.Metadata["cookie"]);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 4)
		{
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			if (rawBinDays.Count == 0)
			{
				if (NoCollectionsRegex().IsMatch(clientSideResponse.Content))
				{
					throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
				}

				throw new InvalidOperationException("No collection dates were found on the page.");
			}

			// Iterate through each row, and create a new bin day object for each bin
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var date = DateUtilities.ParseDateExact(rawBinDay.Groups["date"].Value, "dd/MM/yyyy");

				foreach (Match rawService in ServiceRegex().Matches(rawBinDay.Groups["bins"].Value)!)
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

	/// <summary>
	/// Creates the next client-side request for searching for a postcode, which takes three requests.
	/// </summary>
	private static ClientSideRequest CreateSearchRequest(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for the form page
		if (clientSideResponse == null)
		{
			return new ClientSideRequest
			{
				RequestId = 1,
				Url = _formUrl,
				Method = "GET",
			};
		}
		// Prepare client-side request for submitting the postcode
		else if (clientSideResponse.RequestId == 1)
		{
			return CreateFormRequest(2, clientSideResponse, new()
			{
				{ "BINDAYSV2_PAGENAME", "PAGE1" },
				{ "BINDAYSV2_PAGE1_POSTCODE", postcode },
				{ "BINDAYSV2_FORMACTION_NEXT", "BINDAYSV2_PAGE1_FIELD290" },
			});
		}

		// Prepare client-side request for following the redirect to the list of addresses
		var cookie = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]);

		return new ClientSideRequest
		{
			RequestId = 3,
			Url = clientSideResponse.Headers["location"],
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
				},
			},
		};
	}

	/// <summary>
	/// Creates a client-side request for submitting a page of the form, using the ids from the previous response.
	/// </summary>
	private static ClientSideRequest CreateFormRequest(int requestId, ClientSideResponse clientSideResponse, Dictionary<string, string> fields, string? cookie = null)
	{
		var pageSessionId = PageSessionIdRegex().Match(clientSideResponse.Content).Groups["value"].Value;
		var sessionId = SessionIdRegex().Match(clientSideResponse.Content).Groups["value"].Value;
		var nonce = NonceRegex().Match(clientSideResponse.Content).Groups["value"].Value;

		var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new(fields)
		{
			{ "BINDAYSV2_PAGESESSIONID", pageSessionId },
			{ "BINDAYSV2_SESSIONID", sessionId },
			{ "BINDAYSV2_NONCE", nonce },
			{ "BINDAYSV2_VARIABLES", "" },
			{ "BINDAYSV2_PAGEINSTANCE", "0" },
		});

		var headers = new Dictionary<string, string>
		{
			{ "user-agent", Constants.UserAgent },
			{ "content-type", Constants.FormUrlEncoded },
		};

		if (cookie != null)
		{
			headers.Add("cookie", cookie);
		}

		return new ClientSideRequest
		{
			RequestId = requestId,
			Url = $"https://www.eastrenfrewshire.gov.uk/apiserver/formsservice/http/processsubmission?pageSessionId={pageSessionId}&fsid={sessionId}&fsn={nonce}",
			Method = "POST",
			Headers = headers,
			Body = requestBody,
			Options = new ClientSideOptions
			{
				// Without a cookie, the response sets one that is needed to follow its redirect
				FollowRedirects = cookie != null,
			},
		};
	}
}
