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
/// Collector implementation for Chichester District Council.
/// </summary>
internal sealed partial class ChichesterDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Chichester District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_pageUrl);

	/// <inheritdoc/>
	public override string GovUkId => "chichester";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// The council's service doesn't include the container, so <see cref="GetBinDays"/> adds it. The colours of the
	/// large bins shared by flats, and what homes unsuitable for wheeled bins use, aren't published.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "General waste bin" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Any,
			Keys = [ "General waste other container" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Recycling",
			Colour = new("Burgundy", "#B8253F"),
			Keys = [ "Recycling bin" ],
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Any,
			Keys = [ "Recycling other container" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Orange,
			Keys = [ "Food waste bin" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Orange,
			Keys = [ "Food waste other container" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden" ],
		},
	];

	/// <summary>
	/// The URL of the council's bin day page.
	/// </summary>
	private const string _pageUrl = "https://www.chichester.gov.uk/checkyourbinday";

	/// <summary>
	/// Regex to parse JSONP responses.
	/// </summary>
	[GeneratedRegex(@"^[^(]+\((?<json>.*)\)\s*$", RegexOptions.Singleline)]
	private static partial Regex JsonpRegex();

	/// <summary>
	/// Regex to capture the hidden form fields identifying the form session.
	/// </summary>
	[GeneratedRegex(@"name=""WASTECOLLECTIONCALENDARV7_(?<name>PAGESESSIONID|SESSIONID|NONCE)"" value=""(?<value>[^""]+)""")]
	private static partial Regex HiddenFieldRegex();

	/// <summary>
	/// Regex to capture the Base64-encoded form variables, which hold the collections.
	/// </summary>
	[GeneratedRegex(@"WASTECOLLECTIONCALENDARV7SerializedVariables = ""(?<variables>[^""]+)""")]
	private static partial Regex SerializedVariablesRegex();

	/// <summary>
	/// Regex for the job names of a single home's own bins (e.g. "Empty Bin DOM WASTE 240"), which end with the size.
	/// </summary>
	[GeneratedRegex(@" (?:140|180|240|360|FOOD 23L)$")]
	private static partial Regex HomeBinRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var jsonPayload = $$$"""
			{"id":1,"method":"postcodeSearch","params":{"provider":"Endpoint","postcode":"{{{postcode}}}"}}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"https://www.chichester.gov.uk/apiserver/postcode?callback=cb&jsonrpc={Uri.EscapeDataString(jsonPayload)}",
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
			var json = JsonpRegex().Match(clientSideResponse.Content).Groups["json"].Value;

			using var jsonDoc = JsonDocument.Parse(json);

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			var seenUids = new HashSet<string>();
			foreach (var addressElement in jsonDoc.RootElement.GetProperty("result").EnumerateArray())
			{
				// Each field can be text, a number or null, and only some UPRNs are padded with a leading zero
				var uid = addressElement.GetProperty("uprn").ToString().TrimStart('0');

				// Some properties are listed twice, with their address written in different ways
				if (!seenUids.Add(uid))
				{
					continue;
				}

				string[] addressParts =
				[
					addressElement.GetProperty("company").ToString().Trim(),
					addressElement.GetProperty("line1").ToString().Trim(),
					addressElement.GetProperty("line2").ToString().Trim(),
					addressElement.GetProperty("line3").ToString().Trim(),
					addressElement.GetProperty("line4").ToString().Trim(),
					addressElement.GetProperty("town").ToString().Trim(),
				];

				var address = new Address
				{
					Property = string.Join(", ", addressParts.Where(p => !string.IsNullOrWhiteSpace(p))),
					Postcode = postcode,
					Uid = uid,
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
		// Prepare client-side request for a new form session
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _pageUrl,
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

			// The address is only shown back on the results page, as the UPRN is used to find the collections
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "WASTECOLLECTIONCALENDARV7_PAGESESSIONID", pageSessionId },
				{ "WASTECOLLECTIONCALENDARV7_SESSIONID", sessionId },
				{ "WASTECOLLECTIONCALENDARV7_NONCE", nonce },
				{ "WASTECOLLECTIONCALENDARV7_VARIABLES", "e30=" },
				{ "WASTECOLLECTIONCALENDARV7_PAGENAME", "CALENDAR" },
				{ "WASTECOLLECTIONCALENDARV7_PAGEINSTANCE", "0" },
				{ "WASTECOLLECTIONCALENDARV7_CALENDAR_UPRN", address.Uid! },
				{ "WASTECOLLECTIONCALENDARV7_CALENDAR_ADDRESS", "-" },
				{ "WASTECOLLECTIONCALENDARV7_FORMACTION_NEXT", "WASTECOLLECTIONCALENDARV7_CALENDAR_GETCALENDAR" },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"https://www.chichester.gov.uk/apiserver/formsservice/http/processsubmission?pageSessionId={pageSessionId}&fsid={sessionId}&fsn={nonce}",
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
		else if (clientSideResponse.RequestId == 4)
		{
			var variablesBase64 = SerializedVariablesRegex().Match(clientSideResponse.Content).Groups["variables"].Value;
			var variablesJson = Encoding.UTF8.GetString(Convert.FromBase64String(variablesBase64));

			using var jsonDoc = JsonDocument.Parse(variablesJson);

			var binData = jsonDoc.RootElement.GetProperty("BINDATA").GetProperty("value");
			var errors = binData.GetProperty("Errors").GetString()!;

			if (errors != string.Empty)
			{
				throw new InvalidOperationException($"The council's lookup returned an error: {errors}");
			}

			if (clientSideResponse.Content.Contains("Sorry we are unable to find your waste collection dates", StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			// Iterate through each month in the council's three month calendar
			var binDays = new List<BinDay>();
			foreach (var month in binData.GetProperty("CollectionsByMonth").EnumerateObject())
			{
				// Iterate through each collection, and create a new bin day object
				foreach (var collection in month.Value.EnumerateArray())
				{
					var container = HomeBinRegex().IsMatch(collection.GetProperty(nameof(Name)).GetString()!) ? "bin" : "other container";
					var service = $"{collection.GetProperty("JobType").GetString()!} {container}";

					var binDay = new BinDay
					{
						Date = DateUtilities.ParseDateExact(collection.GetProperty("DisplayDate").GetString()!, "d MMMM yyyy"),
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
