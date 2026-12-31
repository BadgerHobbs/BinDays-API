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
/// Collector implementation for Preston City Council.
/// </summary>
internal sealed partial class PrestonCityCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Preston City Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.preston.gov.uk/binday");

	/// <inheritdoc/>
	public override string GovUkId => "preston";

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
			Colour = new("Black/Grey", "#424242"),
			Keys = [ "Black/grey bin" ],
		},
		new()
		{
			// Shared containers are listed as just "General waste:", so the colon stops this matching the other labels
			Name = "General Waste",
			Colour = BinColour.Any,
			Keys = [ "General waste:" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Pink,
			Keys = [ "Pink bag" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Glass, Cans & Plastic Recycling",
			Colour = BinColour.Yellow,
			Keys = [ "Yellow lidded recycling container" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Paper & Cardboard Recycling",
			Colour = BinColour.Red,
			Keys = [ "Red lidded recycling container" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Food Waste",
			Colour = new("Silver", "#C0C0C0"),
			Keys = [ "Food waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Brown bin" ],
		},
	];

	/// <summary>
	/// The URL of the council's collection day form.
	/// </summary>
	private const string _formUrl = "https://selfservice.preston.gov.uk/service/Forms/FindMyNearest.aspx?Service=bins";

	/// <summary>
	/// Regex for the hidden fields that hold the state of the form.
	/// </summary>
	[GeneratedRegex(@"<input[^>]*?\sname=""(?<name>__VIEWSTATE|__VIEWSTATEGENERATOR|__EVENTVALIDATION)""[^>]*?\svalue=""(?<value>[^""]*)""")]
	private static partial Regex StateFieldRegex();

	/// <summary>
	/// Regex for the properties from the search results, where the second part of the value is the UPRN.
	/// </summary>
	[GeneratedRegex(@"<option\s+(?<selected>selected=""selected""\s+)?value=""(?<value>\d+\|(?<uid>\d+)\|[^""]*)"">(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for each container (e.g. "Food waste:") and its list of collection dates.
	/// </summary>
	[GeneratedRegex(@"<ul><b>(?<service>[^<]+)</b>(?<dates>.*?)</ul>", RegexOptions.Singleline)]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// Regex for the dates within a container's list (e.g. "Thursday 24/12/2026").
	/// </summary>
	[GeneratedRegex(@"<li><span>\s*[A-Za-z]+\s+(?<date>[^<]+?)\s*</span></li>")]
	private static partial Regex DateRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the form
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
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateSearchRequest(postcode, clientSideResponse),
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 2)
		{
			if (clientSideResponse.Content.Contains("Your search returned no results", StringComparison.Ordinal))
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
		// Prepare client-side request for getting the form
		if (clientSideResponse == null)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateFormRequest(),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the property list, as the form only accepts a property it has just listed
		else if (clientSideResponse.RequestId == 1)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateSearchRequest(address.Postcode!, clientSideResponse),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 2)
		{
			var property = AddressRegex().Matches(clientSideResponse.Content)!
				.First(rawAddress => rawAddress.Groups["uid"].Value == address.Uid!);

			// A postcode with a single property has it selected already, with its bins on this page
			if (property.Groups["selected"].Success)
			{
				return ParseBinDays(address, clientSideResponse.Content);
			}

			var clientSideRequest = CreatePostRequest(
				3,
				clientSideResponse,
				clientSideResponse.Options.Metadata["cookie"],
				"ctl00$MainContent$ddlSearchResults",
				"ctl00$MainContent$ddlSearchResults",
				WebUtility.HtmlDecode(property.Groups["value"].Value)
			);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 3)
		{
			return ParseBinDays(address, clientSideResponse.Content);
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// Creates the client-side request for the empty form, which starts the session.
	/// </summary>
	private static ClientSideRequest CreateFormRequest()
	{
		var clientSideRequest = new ClientSideRequest
		{
			RequestId = 1,
			Url = _formUrl,
			Method = "GET",
		};

		return clientSideRequest;
	}

	/// <summary>
	/// Creates the client-side request that searches the form for a postcode.
	/// </summary>
	private static ClientSideRequest CreateSearchRequest(string postcode, ClientSideResponse clientSideResponse)
	{
		var requestCookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]);

		var clientSideRequest = CreatePostRequest(
			2,
			clientSideResponse,
			requestCookies,
			"ctl00$MainContent$btnSearch",
			"ctl00$MainContent$txtAddress",
			postcode
		);

		return clientSideRequest;
	}

	/// <summary>
	/// Creates the client-side request that submits the form, with the state from the previous page and a single input.
	/// </summary>
	private static ClientSideRequest CreatePostRequest(
		int requestId,
		ClientSideResponse clientSideResponse,
		string requestCookies,
		string eventTarget,
		string inputName,
		string inputValue)
	{
		Dictionary<string, string> formData = new()
		{
			{ "__EVENTTARGET", eventTarget },
			// Without the service, the form returns the property's details instead of its bins
			{ "ctl00$MainContent$hdnService", "bins" },
			{ inputName, inputValue },
		};

		// Iterate through each state field, and add it to the form
		foreach (Match stateField in StateFieldRegex().Matches(clientSideResponse.Content)!)
		{
			formData.Add(stateField.Groups["name"].Value, stateField.Groups["value"].Value);
		}

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
			Url = _formUrl,
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
				{ "cookie", requestCookies },
			},
			Body = ProcessingUtilities.ConvertDictionaryToFormData(formData),
			Options = new ClientSideOptions
			{
				Metadata =
				{
					{ "cookie", requestCookies },
				},
			},
		};

		return clientSideRequest;
	}

	/// <summary>
	/// Parses the bin days from the page of a selected property.
	/// </summary>
	private GetBinDaysResponse ParseBinDays(Address address, string content)
	{
		if (content.Contains("No bins/containers have been found for this property", StringComparison.Ordinal))
		{
			throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
		}

		var rawBinDays = BinDaysRegex().Matches(content)!;

		if (rawBinDays.Count == 0)
		{
			throw new InvalidOperationException("Unexpected collections page.");
		}

		// Iterate through each container, and create a new bin day object for each of its dates
		var binDays = new List<BinDay>();
		foreach (Match rawBinDay in rawBinDays)
		{
			var service = WebUtility.HtmlDecode(rawBinDay.Groups["service"].Value).Trim();
			var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, service);
			var rawDates = DateRegex().Matches(rawBinDay.Groups["dates"].Value)!;

			if (rawDates.Count == 0)
			{
				throw new InvalidOperationException($"No collection dates found for {service}");
			}

			foreach (Match rawDate in rawDates)
			{
				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(rawDate.Groups["date"].Value, "dd/MM/yyyy"),
					Address = address,
					Bins = matchedBinTypes,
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
}
