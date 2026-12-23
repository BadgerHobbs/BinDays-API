namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for London Borough of Brent.
/// </summary>
internal sealed partial class LondonBoroughOfBrent : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "London Borough of Brent";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_baseUrl);

	/// <inheritdoc/>
	public override string GovUkId => "brent";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// The council's service names overlap ("Communal rubbish collection" contains "Rubbish collection"), so each key is
	/// the whole iCal summary line, from its "SUMMARY:" prefix to the end of the service name.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = [ "SUMMARY:Rubbish collection" ],
		},
		new()
		{
			Name = "Glass, Cans, Plastic & Cartons Recycling",
			Colour = BinColour.Blue,
			Keys = [ "SUMMARY:Recycling collection" ],
		},
		new()
		{
			Name = "Paper & Cardboard Recycling",
			Colour = BinColour.Blue,
			Keys = [ "SUMMARY:Paper and cardboard (blue sacks) collection" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "SUMMARY:Food waste collection" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "SUMMARY:Garden waste collection" ],
		},
		new()
		{
			Name = "General Waste Sacks",
			Colour = BinColour.Black,
			Keys = [ "SUMMARY:Rubbish (black sacks) collection" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Recycling Sacks",
			Colour = BinColour.Clear,
			Keys = [ "SUMMARY:Recycling (clear sacks) collection" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Communal General Waste",
			Colour = BinColour.Black,
			Keys = [ "SUMMARY:Communal rubbish collection" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Communal Recycling",
			Colour = BinColour.Blue,
			Keys = [ "SUMMARY:Communal recycling collection" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Communal Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "SUMMARY:Communal food waste collection" ],
		},
	];

	/// <summary>
	/// The base URL for the council's waste services.
	/// </summary>
	private const string _baseUrl = "https://recyclingservices.brent.gov.uk/waste";

	/// <summary>
	/// Regex for the addresses from the address select options.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>\d+)"">(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the bin days from the iCal events.
	/// </summary>
	[GeneratedRegex(@"DTSTART;VALUE=DATE:(?<date>\d{8})\r?\n(?<service>SUMMARY:[^\r\n]+)")]
	private static partial Regex BinDaysRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "postcode", postcode },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _baseUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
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
		else if (clientSideResponse.RequestId == 1)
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
		// Prepare client-side request for getting bin days
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/{address.Uid}/calendar.ics",
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 1)
		{
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// An address with no collections gets a complete calendar with no events, so anything else is an error
			var eventCount = clientSideResponse.Content.Split("BEGIN:VEVENT").Length - 1;
			if (!clientSideResponse.Content.TrimEnd().EndsWith("END:VCALENDAR", StringComparison.Ordinal) || rawBinDays.Count != eventCount)
			{
				throw new InvalidOperationException("Unexpected bin collection calendar.");
			}

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value.Trim();
				var date = DateUtilities.ParseDateExact(rawBinDay.Groups["date"].Value, "yyyyMMdd");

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
}
