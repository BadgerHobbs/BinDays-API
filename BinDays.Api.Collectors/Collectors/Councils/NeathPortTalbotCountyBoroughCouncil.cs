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
/// Collector implementation for Neath Port Talbot County Borough Council.
/// </summary>
internal sealed partial class NeathPortTalbotCountyBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Neath Port Talbot County Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_binDayFinderUrl);

	/// <inheritdoc/>
	public override string GovUkId => "neath-port-talbot";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			// The council's label for every home is "Wheelie bin / black bags", so black bags have no entry of their own
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "General Household Rubbish" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden Waste" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Plastic, Tins & Cans Recycling",
			Colour = BinColour.White,
			Keys = [ "Plastic / Tins / Cans" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Cardboard, Cartons & Paper Recycling",
			Colour = BinColour.White,
			Keys = [ "Cardboard, Cartons and Paper" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Black,
			Keys = [ "Glass" ],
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
			Name = "Household Batteries",
			Colour = BinColour.White,
			Keys = [ "Batteries" ],
			Type = BinType.Bag,
		},
	];

	/// <summary>
	/// The URL of the council's bin day finder, which shows each step of the lookup on the same page.
	/// </summary>
	private const string _binDayFinderUrl = "https://www.npt.gov.uk/bins-and-recycling/equipment-and-collections/bin-day-finder/";

	/// <summary>
	/// Regex for the verification token and the encrypted route of the form on the bin day finder.
	/// </summary>
	[GeneratedRegex(@"<input name=""__RequestVerificationToken"" type=""hidden"" value=""(?<token>[^""]+)"" /><input name=""ufprt"" type=""hidden"" value=""(?<ufprt>[^""]+)""")]
	private static partial Regex FormTokensRegex();

	/// <summary>
	/// Regex for the addresses from the postcode search. The uid is the UPRN.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>\d+)"">(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for each collection date (e.g. "Thursday, 24 December (Today)"), and the bins listed below it.
	/// </summary>
	[GeneratedRegex(@"<h2>\s*(?<weekday>[A-Z][a-z]+day),\s*(?<day>\d{1,2})(?:&nbsp;|\s)+(?<month>[A-Z][a-z]+)[^<]*</h2>(?<bins>.*?)(?=<h2|</article>)", RegexOptions.Singleline)]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// Regex for the name of each bin listed below a collection date.
	/// </summary>
	[GeneratedRegex(@"class=""stretched-link[^>]*>(?<service>[^<]+)</a>")]
	private static partial Regex ServiceRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the postcode search form
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _binDayFinderUrl,
				Method = "GET",
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for searching for the postcode
		else if (clientSideResponse.RequestId == 1)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreatePostcodeSearchRequest(postcode, clientSideResponse),
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting the search results
		else if (clientSideResponse.RequestId == 2)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateResultRequest(clientSideResponse),
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 3)
		{
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			if (rawAddresses.Count == 0)
			{
				// The council shows no message when nothing is found, but its page includes the number of addresses
				if (clientSideResponse.Content.Contains("&quot;totalresults&quot; : 0,", StringComparison.Ordinal))
				{
					throw new AddressesNotFoundException(GovUkId, postcode);
				}

				throw new InvalidOperationException("Unexpected address search response.");
			}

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
		// Prepare client-side request for getting the postcode search form. The search is repeated, as the
		// address can only be submitted with the form shown after it.
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _binDayFinderUrl,
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for searching for the postcode
		else if (clientSideResponse.RequestId == 1)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreatePostcodeSearchRequest(address.Postcode!, clientSideResponse),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the address form
		else if (clientSideResponse.RequestId == 2)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateResultRequest(clientSideResponse),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for submitting the address
		else if (clientSideResponse.RequestId == 3)
		{
			if (!clientSideResponse.Content.Contains("name=\"Address\"", StringComparison.Ordinal))
			{
				throw new InvalidOperationException("Address form not found.");
			}

			// The addresses field is required, but its value isn't used
			var clientSideRequest = CreateFormRequest(
				4,
				clientSideResponse,
				clientSideResponse.Options.Metadata["cookie"],
				new()
				{
					{ "Address", address.Uid! },
					{ "Addresses", "{}" },
					{ "action", "Find bin day" },
				}
			);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the collection dates
		else if (clientSideResponse.RequestId == 4)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateResultRequest(clientSideResponse),
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 5)
		{
			// Shown for addresses without collections, such as garages
			if (clientSideResponse.Content.Contains("Collection details not found", StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			if (rawBinDays.Count == 0)
			{
				throw new InvalidOperationException("No collection dates found on the bin day finder.");
			}

			// Iterate through each collection date, and create a bin day object for each of its bins
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var dateString = $"{rawBinDay.Groups["weekday"].Value} {rawBinDay.Groups["day"].Value} {rawBinDay.Groups["month"].Value}";
				var date = DateUtilities.ParseDateInferringYear(dateString, "dddd d MMMM");

				var rawServices = ServiceRegex().Matches(rawBinDay.Groups["bins"].Value)!;

				if (rawServices.Count == 0)
				{
					throw new InvalidOperationException($"No bins found for collection date: {dateString}.");
				}

				// Iterate through each bin, and create a new bin day object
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
	/// Creates the client-side request for searching for a postcode, using the form from the initial page.
	/// </summary>
	private static ClientSideRequest CreatePostcodeSearchRequest(string postcode, ClientSideResponse clientSideResponse)
	{
		var cookie = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]);

		return CreateFormRequest(
			2,
			clientSideResponse,
			cookie,
			new()
			{
				{ "PostCode", postcode },
				{ "action", "Find address" },
			}
		);
	}

	/// <summary>
	/// Creates the client-side request for submitting the form on the current page of the bin day finder.
	/// </summary>
	private static ClientSideRequest CreateFormRequest(
		int requestId,
		ClientSideResponse clientSideResponse,
		string cookie,
		Dictionary<string, string> fields)
	{
		var formTokens = FormTokensRegex().Match(clientSideResponse.Content);

		if (!formTokens.Success)
		{
			throw new InvalidOperationException("Form tokens not found on the bin day finder.");
		}

		fields.Add("__RequestVerificationToken", formTokens.Groups["token"].Value);
		fields.Add("ufprt", formTokens.Groups["ufprt"].Value);

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
			Url = _binDayFinderUrl,
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
				{ "cookie", cookie },
			},
			Body = ProcessingUtilities.ConvertDictionaryToFormData(fields),
			Options = new ClientSideOptions
			{
				FollowRedirects = false,
				Metadata =
				{
					{ "cookie", cookie },
				},
			},
		};

		return clientSideRequest;
	}

	/// <summary>
	/// Creates the client-side request for getting the result of a submitted form, which the council's page
	/// redirects back to itself to show.
	/// </summary>
	private static ClientSideRequest CreateResultRequest(ClientSideResponse clientSideResponse)
	{
		// The page is shown again without redirecting if the form was rejected
		if (!clientSideResponse.Headers.ContainsKey("location"))
		{
			throw new InvalidOperationException("The bin day finder did not accept the form.");
		}

		var cookie = clientSideResponse.Options.Metadata["cookie"];

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = clientSideResponse.RequestId + 1,
			Url = _binDayFinderUrl,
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

		return clientSideRequest;
	}
}
