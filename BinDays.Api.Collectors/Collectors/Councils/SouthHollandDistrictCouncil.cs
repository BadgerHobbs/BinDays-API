namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for South Holland District Council.
/// </summary>
internal sealed partial class SouthHollandDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "South Holland District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_pageUrl);

	/// <inheritdoc/>
	public override string GovUkId => "south-holland";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// Each key is a service from the council's data (e.g. "refuse"), followed by its container (e.g. "BIN").
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "refuse BIN" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "refuse SACK" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "recycling BIN" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Any,
			Keys = [ "recycling SACK" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Purple,
			Keys = [ "paper BIN" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Orange,
			Keys = [ "food CADDY" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "garden" ],
		},
	];

	/// <summary>
	/// The URL of the council's collection dates page.
	/// </summary>
	private const string _pageUrl = "https://www.sholland.gov.uk/mycollections";

	/// <summary>
	/// Regex for the hidden fields of the form, which rejects a submission without all of them.
	/// </summary>
	[GeneratedRegex(@"<input type=""hidden""[^>]*\sname=""(?<name>WASTECOLLECTIONSV3_[^""]+)"" value=""(?<value>[^""]*)""")]
	private static partial Regex HiddenFieldRegex();

	/// <summary>
	/// Regex for the addresses in the address list, skipping its placeholder option.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>\d+)""[^>]*>\s*(?<address>[^<]+?)\s*</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex to capture the Base64-encoded form variables, which hold the collections.
	/// </summary>
	[GeneratedRegex(@"WASTECOLLECTIONSV3SerializedVariables = ""(?<variables>[^""]+)""")]
	private static partial Regex SerializedVariablesRegex();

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
				if (clientSideResponse.Content.Contains("No addresses found for postcode", StringComparison.Ordinal))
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
				{ "WASTECOLLECTIONSV3_ADDRESS_ADDRESSUPRN", address.Uid! },
				{ "WASTECOLLECTIONSV3_FORMACTION_NEXT", "WASTECOLLECTIONSV3_ADDRESS_NEXT3" },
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
			var variablesBase64 = SerializedVariablesRegex().Match(clientSideResponse.Content).Groups["variables"].Value;
			var variablesJson = Encoding.UTF8.GetString(Convert.FromBase64String(variablesBase64));

			using var jsonDoc = JsonDocument.Parse(variablesJson);
			var collections = jsonDoc.RootElement.GetProperty("collectionsData").GetProperty("value");

			if (!collections.GetProperty("success").GetBoolean())
			{
				var errors = collections.GetProperty("errors").GetRawText();

				// The council's form fails with this error when it holds no collections for an address
				if (errors.Contains("Cannot read property 'date' of undefined", StringComparison.Ordinal))
				{
					throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
				}

				throw new InvalidOperationException($"The council's form could not get the collections: {errors}");
			}

			// Iterate through the next collection of each service, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var collection in collections.GetProperty("nextDates").EnumerateArray())
			{
				var service = $"{collection.GetProperty("type").GetString()} {collection.GetProperty("nextType").GetString()}";

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(collection.GetProperty("nextDate").GetString()!, "yyyy-MM-dd"),
					Address = address,
					Bins = ProcessingUtilities.GetMatchingBins(_binTypes, service),
				};

				binDays.Add(binDay);
			}

			// Garden collections have their own field, which is empty without a subscription
			var gardenDate = collections.GetProperty("nextGardenDate").GetString();
			if (!string.IsNullOrEmpty(gardenDate))
			{
				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(gardenDate, "yyyy-MM-dd"),
					Address = address,
					Bins = ProcessingUtilities.GetMatchingBins(_binTypes, "garden"),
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
				{ "WASTECOLLECTIONSV3_COLLECTIONS_SEARCHPROPERTYNAMENUMBER", string.Empty },
				{ "WASTECOLLECTIONSV3_COLLECTIONS_SEARCHPOSTCODE", postcode },
				{ "WASTECOLLECTIONSV3_FORMACTION_NEXT", "WASTECOLLECTIONSV3_COLLECTIONS_START10" },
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
		// Iterate through each hidden field, and add it to the form unless it already has a value
		foreach (Match hiddenField in HiddenFieldRegex().Matches(content)!)
		{
			formFields.TryAdd(hiddenField.Groups["name"].Value, WebUtility.HtmlDecode(hiddenField.Groups["value"].Value));
		}

		var pageSessionId = formFields["WASTECOLLECTIONSV3_PAGESESSIONID"];
		var sessionId = formFields["WASTECOLLECTIONSV3_SESSIONID"];
		var nonce = formFields["WASTECOLLECTIONSV3_NONCE"];

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
			Url = $"https://www.sholland.gov.uk/apiserver/formsservice/http/processsubmission?pageSessionId={pageSessionId}&fsid={sessionId}&fsn={nonce}",
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
			},
			Body = ProcessingUtilities.ConvertDictionaryToFormData(formFields),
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
