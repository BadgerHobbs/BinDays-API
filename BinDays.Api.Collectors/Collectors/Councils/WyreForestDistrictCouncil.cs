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
/// Collector implementation for Wyre Forest District Council.
/// </summary>
internal sealed partial class WyreForestDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Wyre Forest District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_baseUrl);

	/// <inheritdoc/>
	public override string GovUkId => "wyre-forest";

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
			Keys = [ "Rubbish" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden" ],
		},
	];

	/// <summary>
	/// The URL of the council's collection days form.
	/// </summary>
	private const string _baseUrl = "https://forms.wyreforestdc.gov.uk/wastecollections";

	/// <summary>
	/// The message the form shows when it has no addresses for a postcode, or no collections for an address.
	/// </summary>
	private const string _noResultsMessage = "API error: No results returned";

	/// <summary>
	/// Regex for the request verification token from the form.
	/// </summary>
	[GeneratedRegex(@"name=""__RequestVerificationToken"" type=""hidden"" value=""(?<token>[^""]+)""")]
	private static partial Regex TokenRegex();

	/// <summary>
	/// Regex for the addresses from the address list.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>\d+)""[^>]*>\s*(?<address>[^<]+?)\s*</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the services and their next collection dates from the results.
	/// </summary>
	[GeneratedRegex(@"<h3 class=""service-name"">(?<service>[^<]+)</h3>\s*<p class=""detail-row next-collection"">\s*<span class=""label"">Next collection</span>\s*<span class=""value highlight"">(?<date>[^<]+)</span>")]
	private static partial Regex BinDaysRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the form's token
		if (clientSideResponse == null)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateFormRequest(),
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting addresses
		else if (clientSideResponse.RequestId == 1)
		{
			var clientSideRequest = CreateFormSubmission(clientSideResponse, "LookupPostcode", new()
			{
				{ "Postcode", postcode },
			});

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 2)
		{
			if (clientSideResponse.Content.Contains(_noResultsMessage, StringComparison.Ordinal))
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			if (rawAddresses.Count == 0)
			{
				throw new InvalidOperationException("Unexpected address search results page.");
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
		// Prepare client-side request for getting the form's token
		if (clientSideResponse == null)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateFormRequest(),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 1)
		{
			var clientSideRequest = CreateFormSubmission(clientSideResponse, "GetCollections", new()
			{
				{ "Postcode", address.Postcode! },
				{ "SelectedUprn", address.Uid! },
			});

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 2)
		{
			if (clientSideResponse.Content.Contains(_noResultsMessage, StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			if (rawBinDays.Count == 0)
			{
				throw new InvalidOperationException("Unexpected collections page.");
			}

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value.Trim();
				var date = DateUtilities.ParseDateExact(rawBinDay.Groups["date"].Value.Trim(), "dddd, d MMMM yyyy");

				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, service);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = matchedBinTypes,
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
	/// Creates the client-side request for the form, which provides the token and cookie needed to submit it.
	/// </summary>
	private static ClientSideRequest CreateFormRequest()
	{
		return new ClientSideRequest
		{
			RequestId = 1,
			Url = _baseUrl,
			Method = "GET",
		};
	}

	/// <summary>
	/// Creates the client-side request for submitting the form, using the token and cookie from the form's response.
	/// </summary>
	private static ClientSideRequest CreateFormSubmission(
		ClientSideResponse formResponse,
		string action,
		Dictionary<string, string> fields)
	{
		var setCookieHeader = formResponse.Headers["set-cookie"];
		fields.Add("__RequestVerificationToken", TokenRegex().Match(formResponse.Content).Groups["token"].Value);

		return new ClientSideRequest
		{
			RequestId = 2,
			Url = $"{_baseUrl}/Home/{action}",
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
				{ "cookie", ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader) },
			},
			Body = ProcessingUtilities.ConvertDictionaryToFormData(fields),
		};
	}
}
