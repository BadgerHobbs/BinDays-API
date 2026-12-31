namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for City and County of Swansea Council.
/// </summary>
internal sealed partial class CityAndCountyOfSwanseaCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "City and County of Swansea Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_pageUrl);

	/// <inheritdoc/>
	public override string GovUkId => "swansea";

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
			Keys = [ "Non-recyclables" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Paper & Cardboard Recycling",
			Colour = BinColour.Green,
			Keys = [ "Paper and cardboard" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Glass & Cans Recycling",
			Colour = BinColour.Green,
			Keys = [ "Glass and cans" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Plastic Recycling",
			Colour = BinColour.Pink,
			Keys = [ "Plastic" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.White,
			Keys = [ "Garden waste" ],
			Type = BinType.Sack,
		},
	];

	/// <summary>
	/// The URL of the council's collection search page.
	/// </summary>
	private const string _pageUrl = "https://www.swansea.gov.uk/recyclingsearch";

	/// <summary>
	/// Regex to parse JSONP responses.
	/// </summary>
	[GeneratedRegex(@"^[^(]+\((?<json>.*)\)\s*$", RegexOptions.Singleline)]
	private static partial Regex JsonpRegex();

	/// <summary>
	/// Regex to capture the hidden form fields identifying the form session.
	/// </summary>
	[GeneratedRegex(@"name=""RECYCLINGSEARCHMYACCOUNT_(?<name>PAGESESSIONID|SESSIONID|NONCE)"" value=""(?<value>[^""]+)""")]
	private static partial Regex HiddenFieldRegex();

	/// <summary>
	/// Regex for each week's card, with its colour, next collection date and list of items collected.
	/// </summary>
	[GeneratedRegex(@"<article class=""[^""]*myaccount-block__collection--(?<week>green|pink)"">(?:(?!</article>).)*?myaccount-block__date--\k<week>"">\s*(?<date>\d{2}/\d{2}/\d{4})\s*</p>(?:(?!</article>).)*?<ul class=""myaccount-block__list"">(?<items>\s*<li.*?)</ul>", RegexOptions.Singleline)]
	private static partial Regex WeekRegex();

	/// <summary>
	/// Regex for the items collected in a week.
	/// </summary>
	[GeneratedRegex(@"<li[^>]*>\s*(?<item>.*?)\s*</li>", RegexOptions.Singleline)]
	private static partial Regex ItemRegex();

	/// <summary>
	/// Regex for each month in the collection calendar.
	/// </summary>
	[GeneratedRegex(@"<caption>\s*(?<month>[A-Za-z]+ \d{4})\s*</caption>(?<days>.*?)</table>", RegexOptions.Singleline)]
	private static partial Regex CalendarMonthRegex();

	/// <summary>
	/// Regex for the days in a calendar month that are marked with a collection.
	/// </summary>
	[GeneratedRegex(@"<td class=""calendar-(?<week>[a-z]+)"">\s*(?<day>\d{1,2})\s*</td>")]
	private static partial Regex CalendarDayRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var jsonPayload = $$$"""
			{"id":1,"method":"postcodeSearch","params":{"provider":"","postcode":"{{{postcode}}}"}}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"https://www.swansea.gov.uk/apiserver/postcode?callback=cb&jsonrpc={Uri.EscapeDataString(jsonPayload)}",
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
			foreach (var addressElement in jsonDoc.RootElement.GetProperty("result").EnumerateArray())
			{
				string[] addressParts =
				[
					addressElement.GetProperty("company").GetString()!.Trim(),
					addressElement.GetProperty("line1").GetString()!.Trim(),
					addressElement.GetProperty("line2").GetString()!.Trim(),
					addressElement.GetProperty("line3").GetString()!.Trim(),
					addressElement.GetProperty("line4").GetString()!.Trim(),
					addressElement.GetProperty("line5").GetString()!.Trim(),
					addressElement.GetProperty("town").GetString()!.Trim(),
				];

				var address = new Address
				{
					Property = string.Join(", ", addressParts.Where(p => !string.IsNullOrWhiteSpace(p))),
					Postcode = postcode,
					// The council's "udprn" field holds the property's UPRN
					Uid = addressElement.GetProperty("udprn").GetString()!,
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
		// Prepare client-side request for a new form session. A session must never be reused for
		// another address, as the council shows the previous address's dates if a lookup fails.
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

			// The form requires the address lines, but only the UPRN is used to find the collections
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "RECYCLINGSEARCHMYACCOUNT_PAGESESSIONID", pageSessionId },
				{ "RECYCLINGSEARCHMYACCOUNT_SESSIONID", sessionId },
				{ "RECYCLINGSEARCHMYACCOUNT_NONCE", nonce },
				{ "RECYCLINGSEARCHMYACCOUNT_VARIABLES", "e30=" },
				{ "RECYCLINGSEARCHMYACCOUNT_ADDRESSLINE1", "-" },
				{ "RECYCLINGSEARCHMYACCOUNT_ADDRESSLINE2", "-" },
				{ "RECYCLINGSEARCHMYACCOUNT_ADDRESSLINE3", "" },
				{ "RECYCLINGSEARCHMYACCOUNT_TOWN", "-" },
				{ "RECYCLINGSEARCHMYACCOUNT_POSTCODE", address.Postcode! },
				{ "RECYCLINGSEARCHMYACCOUNT_UPRN", address.Uid! },
				{ "RECYCLINGSEARCHMYACCOUNT_FORMACTION_NEXT", "RECYCLINGSEARCHMYACCOUNT_NEXTBUTTON" },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"https://www.swansea.gov.uk/apiserver/formsservice/http/processsubmission?pageSessionId={pageSessionId}&fsid={sessionId}&fsn={nonce}",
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
			if (clientSideResponse.Content.Contains("No collection details returned", StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var nextBinDays = new List<BinDay>();
			var calendarBins = new Dictionary<string, IReadOnlyCollection<Bin>>();

			// Iterate through each week, and get the bins collected on its next collection date
			foreach (Match week in WeekRegex().Matches(clientSideResponse.Content)!)
			{
				// Iterate through each item, and add its matching bins
				var bins = new List<Bin>();
				foreach (Match item in ItemRegex().Matches(week.Groups["items"].Value)!)
				{
					bins.AddRange(ProcessingUtilities.GetMatchingBins(_binTypes, item.Groups["item"].Value));
				}

				var nextBinDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(week.Groups["date"].Value, "dd/MM/yyyy"),
					Address = address,
					Bins = [.. bins],
				};

				nextBinDays.Add(nextBinDay);

				// The calendar runs through the winter break in garden waste collections without
				// marking it, so garden waste is only returned for the next collection date.
				calendarBins.Add(week.Groups["week"].Value, [.. bins.Where(bin => bin.Name != "Garden Waste")]);
			}

			var calendarBinDays = new List<BinDay>();

			// Iterate through each month in the calendar
			foreach (Match month in CalendarMonthRegex().Matches(clientSideResponse.Content)!)
			{
				// Iterate through each marked day, and create a new bin day object for each of its weeks
				foreach (Match day in CalendarDayRegex().Matches(month.Groups["days"].Value)!)
				{
					var date = DateUtilities.ParseDateExact($"{day.Groups["day"].Value} {month.Groups["month"].Value}", "d MMMM yyyy");

					var week = day.Groups["week"].Value;
					string[] weeks = week == "both" ? ["green", "pink"] : [week];

					foreach (var weekColour in weeks)
					{
						var binDay = new BinDay
						{
							Date = date,
							Address = address,
							Bins = calendarBins[weekColour],
						};

						calendarBinDays.Add(binDay);
					}
				}
			}

			// The council always shows a year of dates, so none means the lookup failed or the page has changed
			if (calendarBinDays.Count == 0)
			{
				throw new InvalidOperationException("No collection calendar was found on the results page.");
			}

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays([.. nextBinDays, .. calendarBinDays]),
			};

			return getBinDaysResponse;
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}
}
