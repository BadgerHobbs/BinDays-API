namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for South Norfolk Council.
/// </summary>
internal sealed partial class SouthNorfolkCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "South Norfolk Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.southnorfolkandbroadland.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "south-norfolk";

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes = [
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Ref date", "Ref this" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Green,
			Keys = [ "Rec date", "Rec this" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Grn date", "Grn this" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "Foo date", "Foo this" ],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// The base URL for the South Norfolk collection service.
	/// </summary>
	private const string _baseUrl = "https://collections-southnorfolk.azurewebsites.net";

	/// <summary>
	/// The URL for the address search, as the collection service's own search stops at 35 addresses.
	/// </summary>
	private const string _addressSearchUrl = "https://area.southnorfolkandbroadland.gov.uk/FindAddress";

	/// <summary>
	/// Regex for the request verification token.
	/// </summary>
	[GeneratedRegex(@"<input name=""__RequestVerificationToken"" type=""hidden"" value=""(?<token>[^""]+)"" />")]
	private static partial Regex TokenRegex();

	/// <summary>
	/// Regex for South Norfolk addresses (authority 2630), as the search also covers Broadland.
	/// </summary>
	[GeneratedRegex(@"<option value=""0*(?<uprn>\d+);[^""]*;2630"">(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for extracting the encoded calendar content from the SOAP response.
	/// </summary>
	[GeneratedRegex(@"<getRoundCalendarForUPRNResult>(?<calendar>.*?)</getRoundCalendarForUPRNResult>", RegexOptions.Singleline)]
	private static partial Regex CalendarContentRegex();

	/// <summary>
	/// Regex for extracting month calendar tables.
	/// </summary>
	[GeneratedRegex(@"<table[^>]*?>.*?<b>(?<month>[A-Za-z]+) (?<year>\d{4})</b>.*?</table>", RegexOptions.Singleline)]
	private static partial Regex MonthTableRegex();

	/// <summary>
	/// Regex for extracting table rows.
	/// </summary>
	[GeneratedRegex(@"<tr>(?<row>.*?)</tr>", RegexOptions.Singleline)]
	private static partial Regex RowRegex();

	/// <summary>
	/// Regex for extracting table cells.
	/// </summary>
	[GeneratedRegex(@"<td[^>]*>(?<cell>.*?)</td>", RegexOptions.Singleline)]
	private static partial Regex CellRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the token
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _addressSearchUrl,
				Method = "GET",
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting addresses
		else if (clientSideResponse.RequestId == 1)
		{
			var token = TokenRegex().Match(clientSideResponse.Content).Groups["token"].Value;

			var setCookieHeader = clientSideResponse.Headers["set-cookie"];
			var requestCookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader);

			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "Postcode", postcode },
				{ "__RequestVerificationToken", token },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _addressSearchUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
					{ "cookie", requestCookies },
				},
				Body = requestBody,
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 2)
		{
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var address = new Address
				{
					Property = WebUtility.HtmlDecode(rawAddress.Groups["address"].Value).Trim(),
					Postcode = postcode,
					Uid = rawAddress.Groups["uprn"].Value,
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
		// Prepare client-side request for loading the calendar page
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/calendar.aspx",
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for fetching the calendar data
		else if (clientSideResponse.RequestId == 1)
		{
			var setCookieHeader = clientSideResponse.Headers["set-cookie"];
			var requestCookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader);

			var requestBody = $$"""
			<?xml version="1.0" encoding="utf-8"?>
			<soap:Envelope xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:soap="http://schemas.xmlsoap.org/soap/envelope/">
			  <soap:Body>
			    <getRoundCalendarForUPRN xmlns="http://webaspx-collections.azurewebsites.net/">
			      <council>SNO</council>
			      <UPRN>{{address.Uid!}}</UPRN>
			      <from>Chtml</from>
			    </getRoundCalendarForUPRN>
			  </soap:Body>
			</soap:Envelope>
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{_baseUrl}/WSCollExternal.asmx",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", "text/xml; charset=utf-8" },
					{ "cookie", requestCookies },
				},
				Body = requestBody,
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin collection dates from the SOAP response
		else if (clientSideResponse.RequestId == 2)
		{
			var encodedCalendar = CalendarContentRegex().Match(clientSideResponse.Content).Groups["calendar"].Value;
			var decodedCalendar = WebUtility.HtmlDecode(encodedCalendar);

			var rawMonthTables = MonthTableRegex().Matches(decodedCalendar)!;

			// Iterate through each month table, and extract collection dates
			var binDays = new List<BinDay>();
			foreach (Match monthTable in rawMonthTables)
			{
				var monthName = monthTable.Groups["month"].Value;
				var yearValue = monthTable.Groups["year"].Value;

				var firstOfMonth = DateUtilities.ParseDateExact(
					$"1 {monthName} {yearValue}",
					"d MMMM yyyy"
				);

				var daysInMonth = DateTime.DaysInMonth(firstOfMonth.Year, firstOfMonth.Month);

				var offset = firstOfMonth.DayOfWeek switch
				{
					DayOfWeek.Monday => 0,
					DayOfWeek.Tuesday => 1,
					DayOfWeek.Wednesday => 2,
					DayOfWeek.Thursday => 3,
					DayOfWeek.Friday => 4,
					DayOfWeek.Saturday => 5,
					DayOfWeek.Sunday => 6,
					_ => throw new InvalidOperationException("Invalid day of week."),
				};

				var rows = RowRegex().Matches(monthTable.Value)!;

				for (var rowIndex = 2; rowIndex < rows.Count; rowIndex++)
				{
					var weekIndex = rowIndex - 2;
					var cells = CellRegex().Matches(rows[rowIndex].Groups["row"].Value)!;

					for (var cellIndex = 1; cellIndex < cells.Count; cellIndex++)
					{
						var columnIndex = cellIndex - 1;
						var day = weekIndex * 7 + columnIndex - offset + 1;

						if (day < 1 || day > daysInMonth)
						{
							continue;
						}

						var cellContent = cells[cellIndex].Groups["cell"].Value;

						if (!cellContent.Contains("<svg", StringComparison.Ordinal))
						{
							continue;
						}

						var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, cellContent);

						if (matchedBinTypes.Count == 0)
						{
							continue;
						}

						var date = new DateOnly(firstOfMonth.Year, firstOfMonth.Month, day);

						binDays.Add(new BinDay
						{
							Date = date,
							Address = address,
							Bins = matchedBinTypes,
						});
					}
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
