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
/// Collector implementation for St Helens Council.
/// </summary>
internal sealed partial class StHelensCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "St Helens Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_pageUrl);

	/// <inheritdoc/>
	public override string GovUkId => "st-helens";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Brown,
			Keys = [ "General non-recyclable waste" ],
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Black,
			Keys = [ "Recycling" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Cardboard Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Paper Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Plastics & Cans Recycling",
			Colour = BinColour.White,
			Keys = [ "Recycling" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "Recycling" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden waste" ],
		},
	];

	/// <summary>
	/// The URL of the council's collection dates page.
	/// </summary>
	private const string _pageUrl = "https://www.sthelens.gov.uk/article/3473/Check-your-collection-dates";

	/// <summary>
	/// Regex to capture the hidden form fields identifying the form session.
	/// </summary>
	[GeneratedRegex(@"name=""RESIDENTCOLLECTIONDATES_(?<name>PAGESESSIONID|SESSIONID|NONCE)"" value=""(?<value>[^""]+)""")]
	private static partial Regex HiddenFieldRegex();

	/// <summary>
	/// Regex for the addresses in the address list, skipping its placeholder option.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>\d+)""[^>]*>\s*(?<address>[^<]+?)\s*</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for each month in the collections table, with its rows.
	/// </summary>
	[GeneratedRegex(@"<th[^>]*>\s*(?<month>[A-Za-z]+ \d{4})\s*</th>(?<rows>(?:(?!<th|</table>).)*)", RegexOptions.Singleline)]
	private static partial Regex MonthRegex();

	/// <summary>
	/// Regex for each collection in a month, made up of day, weekday, icons and services cells.
	/// </summary>
	[GeneratedRegex(@"<td[^>]*>\s*(?<day>\d{1,2})\s*</td>\s*<td[^>]*>\s*[A-Za-z]+\s*</td>\s*<td[^>]*>(?:(?!</td>).)*</td>\s*<td[^>]*>\s*(?<services>[^<]*?)\s*</td>", RegexOptions.Singleline)]
	private static partial Regex CollectionRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for the next step of the postcode search
		if (clientSideResponse == null || clientSideResponse.RequestId < 4)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreatePostcodeSearchRequest(postcode, clientSideResponse),
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 4)
		{
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			if (rawAddresses.Count == 0)
			{
				// The council's form shows this error instead of an address list when a postcode has no addresses
				if (clientSideResponse.Content.Contains("Something went wrong with your form", StringComparison.Ordinal))
				{
					throw new AddressesNotFoundException(GovUkId, postcode);
				}

				throw new InvalidOperationException("No address list was found on the page.");
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var address = new Address
				{
					Property = WebUtility.HtmlDecode(rawAddress.Groups["address"].Value),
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
		// Prepare client-side request for the next step of the postcode search. The form only accepts
		// an address once its postcode has been searched for and the address list has been loaded.
		if (clientSideResponse == null || clientSideResponse.RequestId < 4)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreatePostcodeSearchRequest(address.Postcode!, clientSideResponse),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for submitting the selected address
		else if (clientSideResponse.RequestId == 4)
		{
			var cookies = clientSideResponse.Options.Metadata["cookie"];

			var clientSideRequest = CreateFormSubmissionRequest(5, clientSideResponse.Content, new()
			{
				{ "RESIDENTCOLLECTIONDATES_PAGEINSTANCE", "1" },
				{ "RESIDENTCOLLECTIONDATES_PAGE1_NOADDRESSESLAYOUT", "false" },
				{ "RESIDENTCOLLECTIONDATES_PAGE1_ADDRESSESLAYOUT", "true" },
				{ "RESIDENTCOLLECTIONDATES_PAGE1_ADDRESS", address.Uid! },
				{ "RESIDENTCOLLECTIONDATES_FORMACTION_NEXT", "RESIDENTCOLLECTIONDATES_PAGE1_ADDRESSNEXT" },
			}, cookies);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the collection dates
		else if (clientSideResponse.RequestId == 5)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateRedirectRequest(6, clientSideResponse, clientSideResponse.Options.Metadata["cookie"]),
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 6)
		{
			// The council's page shows this error when it holds no collections for an address
			if (clientSideResponse.Content.Contains("Cannot read property 'nextCollection' of null", StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			// Iterate through each month in the collections table
			var binDays = new List<BinDay>();
			foreach (Match month in MonthRegex().Matches(clientSideResponse.Content)!)
			{
				// Iterate through each collection, and create a new bin day object
				foreach (Match collection in CollectionRegex().Matches(month.Groups["rows"].Value)!)
				{
					// Services collected on the same day are listed together, e.g. "General non-recyclable waste & Recycling"
					var services = WebUtility.HtmlDecode(collection.Groups["services"].Value).Split('&', StringSplitOptions.TrimEntries);

					var binDay = new BinDay
					{
						Date = DateUtilities.ParseDateExact($"{collection.Groups["day"].Value} {month.Groups["month"].Value}", "d MMMM yyyy"),
						Address = address,
						Bins = [.. services.SelectMany(service => ProcessingUtilities.GetMatchingBins(_binTypes, service))],
					};

					binDays.Add(binDay);
				}
			}

			// The council always shows several months of dates, so none means the lookup failed or the page has changed
			if (binDays.Count == 0)
			{
				throw new InvalidOperationException("No collection dates were found on the results page.");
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
	/// Creates the client-side request for the next step of the postcode search (requests 1 to 4), which
	/// ends with the page containing the address list. Both lookups start with it, in a new form session.
	/// </summary>
	private static ClientSideRequest CreatePostcodeSearchRequest(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for a new form session
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _pageUrl,
				Method = "GET",
			};

			return clientSideRequest;
		}
		// Prepare client-side request for submitting the postcode
		else if (clientSideResponse.RequestId == 1)
		{
			var clientSideRequest = CreateFormSubmissionRequest(2, clientSideResponse.Content, new()
			{
				{ "RESIDENTCOLLECTIONDATES_PAGEINSTANCE", "0" },
				{ "RESIDENTCOLLECTIONDATES_PAGE1_POSTCODE", postcode },
				{ "RESIDENTCOLLECTIONDATES_FORMACTION_NEXT", "RESIDENTCOLLECTIONDATES_PAGE1_FINDADDRESS" },
			});

			return clientSideRequest;
		}
		// Prepare client-side request for verifying the form session's cookie
		else if (clientSideResponse.RequestId == 2)
		{
			var cookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]);

			return CreateRedirectRequest(3, clientSideResponse, cookies);
		}
		// Prepare client-side request for getting the address list
		else if (clientSideResponse.RequestId == 3)
		{
			return CreateRedirectRequest(4, clientSideResponse, clientSideResponse.Options.Metadata["cookie"]);
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// Creates a client-side request that submits the form on the given page.
	/// </summary>
	private static ClientSideRequest CreateFormSubmissionRequest(int requestId, string content, Dictionary<string, string> formFields, string? cookies = null)
	{
		var hiddenFields = HiddenFieldRegex().Matches(content)!.ToDictionary(
			x => x.Groups["name"].Value,
			x => x.Groups["value"].Value
		);

		var pageSessionId = hiddenFields["PAGESESSIONID"];
		var sessionId = hiddenFields["SESSIONID"];
		var nonce = hiddenFields["NONCE"];

		var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new(formFields)
		{
			{ "RESIDENTCOLLECTIONDATES_PAGESESSIONID", pageSessionId },
			{ "RESIDENTCOLLECTIONDATES_SESSIONID", sessionId },
			{ "RESIDENTCOLLECTIONDATES_NONCE", nonce },
			{ "RESIDENTCOLLECTIONDATES_VARIABLES", "e30=" },
			{ "RESIDENTCOLLECTIONDATES_PAGENAME", "PAGE1" },
		});

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
			Url = $"https://www.sthelens.gov.uk/apiserver/formsservice/http/processsubmission?pageSessionId={pageSessionId}&fsid={sessionId}&fsn={nonce}",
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

		// The first submission of a session has no cookie yet
		if (cookies != null)
		{
			clientSideRequest.Headers.Add("cookie", cookies);
			clientSideRequest.Options.Metadata.Add("cookie", cookies);
		}

		return clientSideRequest;
	}

	/// <summary>
	/// Creates a client-side request that follows the redirect in the given response.
	/// </summary>
	private static ClientSideRequest CreateRedirectRequest(int requestId, ClientSideResponse clientSideResponse, string cookies)
	{
		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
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

		return clientSideRequest;
	}
}
