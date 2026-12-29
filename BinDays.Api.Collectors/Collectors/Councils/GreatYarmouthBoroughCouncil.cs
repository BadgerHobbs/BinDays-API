namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Great Yarmouth Borough Council.
/// </summary>
internal sealed partial class GreatYarmouthBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Great Yarmouth Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_pageUrl);

	/// <inheritdoc/>
	public override string GovUkId => "great-yarmouth";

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
			Keys = [ "General Waste" ],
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
	/// The URL of the council's collection days page.
	/// </summary>
	private const string _pageUrl = "https://myaccount.great-yarmouth.gov.uk/find-my-waste-collection-days";

	/// <summary>
	/// The prefix of the names of the form's fields.
	/// </summary>
	private const string _fieldPrefix = "WASTECOLLECTIONCALENDARV2_";

	/// <summary>
	/// Regex to capture the hidden form fields identifying the form session.
	/// </summary>
	[GeneratedRegex(@"name=""WASTECOLLECTIONCALENDARV2_(?<name>PAGESESSIONID|SESSIONID|NONCE)"" value=""(?<value>[^""]+)""")]
	private static partial Regex HiddenFieldRegex();

	/// <summary>
	/// Regex for the dates and descriptions of the collections from the results page.
	/// </summary>
	[GeneratedRegex(@"<div class=""collection-detail"">\s*<b>\s*\w+\s+(?<date>\d+ \w+)\s*</b>\s*<br\s*/?>\s*(?<description>[^<]+)")]
	private static partial Regex CollectionsRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateAddressSearchRequest(postcode),
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var addressElement in jsonDoc.RootElement.GetProperty("result").EnumerateArray())
			{
				var address = new Address
				{
					Property = addressElement.GetProperty("formattedAddress").GetString()!.Trim(),
					Postcode = postcode,
					Uid = addressElement.GetProperty("uprn").GetString()!,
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
		// Prepare client-side request for getting the council's record of the address
		if (clientSideResponse == null)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateAddressSearchRequest(address.Postcode!),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for a new form session
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			var addressRecord = jsonDoc.RootElement.GetProperty("result").EnumerateArray()
				.Single(x => x.GetProperty("uprn").GetString() == address.Uid);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _pageUrl,
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "addressRecord", addressRecord.GetRawText() },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for submitting the selected address
		else if (clientSideResponse.RequestId == 2)
		{
			var hiddenFields = HiddenFieldRegex().Matches(clientSideResponse.Content)!.ToDictionary(
				x => x.Groups["name"].Value,
				x => x.Groups["value"].Value
			);

			var pageSessionId = hiddenFields["PAGESESSIONID"];
			var sessionId = hiddenFields["SESSIONID"];
			var nonce = hiddenFields["NONCE"];

			var addressRecordJson = clientSideResponse.Options.Metadata["addressRecord"];

			using var jsonDoc = JsonDocument.Parse(addressRecordJson);
			var addressRecord = jsonDoc.RootElement;

			// The form finds the collections from this record, and returns dates for no address without it
			var variables = $$$"""
			{"ALcurrentRecord":{"value":{{{addressRecordJson}}},"scope":"SERVERCLIENTWITHUPDATE"}}
			""";

			// The form rejects a submission without all of its fields, even when they are empty
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ $"{_fieldPrefix}PAGESESSIONID", pageSessionId },
				{ $"{_fieldPrefix}SESSIONID", sessionId },
				{ $"{_fieldPrefix}NONCE", nonce },
				{ $"{_fieldPrefix}VARIABLES", Convert.ToBase64String(Encoding.UTF8.GetBytes(variables)) },
				{ $"{_fieldPrefix}PAGENAME", "ADDRESS" },
				{ $"{_fieldPrefix}PAGEINSTANCE", "0" },
				{ $"{_fieldPrefix}ADDRESS_FINDANADDRESS", "true" },
				{ $"{_fieldPrefix}ADDRESS_ALSF", address.Postcode! },
				{ $"{_fieldPrefix}ADDRESS_ALML", address.Uid! },
				{ $"{_fieldPrefix}ADDRESS_UPRN", address.Uid! },
				{ $"{_fieldPrefix}ADDRESS_PROPERTY", addressRecord.GetProperty("property").GetString()! },
				{ $"{_fieldPrefix}ADDRESS_STREET", addressRecord.GetProperty("street").GetString()! },
				{ $"{_fieldPrefix}ADDRESS_AREA", addressRecord.GetProperty("line2").GetString()! },
				{ $"{_fieldPrefix}ADDRESS_TOWN", addressRecord.GetProperty("town").GetString()! },
				{ $"{_fieldPrefix}ADDRESS_COUNTY", addressRecord.GetProperty("county").GetString()! },
				{ $"{_fieldPrefix}ADDRESS_POSTCODE", address.Postcode! },
				{ $"{_fieldPrefix}ADDRESS_COUNTRY", string.Empty },
				{ $"{_fieldPrefix}ADDRESS_ADDRESSKNOWN", "false" },
				{ $"{_fieldPrefix}ADDRESS_CONFIGNOTOKAY", "false" },
				{ $"{_fieldPrefix}FORMACTION_NEXT", $"{_fieldPrefix}ADDRESS_LOOKUPVBUTTON" },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = $"https://myaccount.great-yarmouth.gov.uk/apiserver/formsservice/http/processsubmission?pageSessionId={pageSessionId}&fsid={sessionId}&fsn={nonce}",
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
		else if (clientSideResponse.RequestId == 3)
		{
			var cookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 4,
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
		else if (clientSideResponse.RequestId == 4)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 5,
				Url = clientSideResponse.Headers["location"],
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
		else if (clientSideResponse.RequestId == 5)
		{
			if (clientSideResponse.Content.Contains("There were no waste collections found for this address", StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			// The page shows dates which aren't for any address if the form didn't use the address
			if (clientSideResponse.Content.Contains("Waste collections scheduled for :", StringComparison.Ordinal))
			{
				throw new InvalidOperationException("The collections page isn't for the selected address.");
			}

			var rawCollections = CollectionsRegex().Matches(clientSideResponse.Content)!;

			if (rawCollections.Count == 0)
			{
				throw new InvalidOperationException("Unexpected collections page.");
			}

			// Iterate through each collection, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawCollection in rawCollections)
			{
				var description = rawCollection.Groups["description"].Value.Trim();

				// Exclude dates which can be booked for a bulky collection, as nothing is collected unless one is
				if (description.StartsWith("This date is available for a bulky collection", StringComparison.Ordinal))
				{
					continue;
				}

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateInferringYear(rawCollection.Groups["date"].Value, "d MMMM"),
					Address = address,
					Bins = ProcessingUtilities.GetMatchingBins(_binTypes, description),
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
	/// Creates the client-side request for getting the council's records of the addresses in a postcode.
	/// </summary>
	private static ClientSideRequest CreateAddressSearchRequest(string postcode)
	{
		var requestBody = $$$"""
		{"id":1,"method":"postcodeSearch","params":{"provider":"","postcode":"{{{postcode}}}"}}
		""";

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = 1,
			Url = "https://myaccount.great-yarmouth.gov.uk/apiserver/postcode",
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.ApplicationJson },
			},
			Body = requestBody,
		};

		return clientSideRequest;
	}
}
