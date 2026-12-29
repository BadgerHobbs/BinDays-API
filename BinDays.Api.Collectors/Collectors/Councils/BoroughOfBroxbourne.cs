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
/// Collector implementation for Borough of Broxbourne.
/// </summary>
internal sealed partial class BoroughOfBroxbourne : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Borough of Broxbourne";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.broxbourne.gov.uk/bin-collection-date");

	/// <inheritdoc/>
	public override string GovUkId => "broxbourne";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// The council lists general waste as "Domestic" for every home, so <see cref="GetBinDays"/> adds the container.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Domestic Bin" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Any,
			Keys = [ "Domestic Other Container" ],
			Type = BinType.Container,
		},
		new()
		{
			Name = "Cans & Plastic Recycling",
			Colour = BinColour.Black,
			Keys = [ "Recycling" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Paper & Cardboard Recycling",
			Colour = BinColour.Black,
			Keys = [ "Recycling" ],
			Type = BinType.Box,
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
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "Food" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Green Waste" ],
		},
	];

	/// <summary>
	/// The URL of the council's collection day form.
	/// </summary>
	private const string _formUrl = "https://www.broxbourne.gov.uk/xfp/form/205";

	/// <summary>
	/// The number of the form's first page, which searches for an address.
	/// </summary>
	private const string _page = "490";

	/// <summary>
	/// The name of the form's address question.
	/// </summary>
	private const string _addressQuestion = "qacf7e570cf99fae4cb3a2e14d5a75fd0d6561058";

	/// <summary>
	/// Regex for the addresses from the property options.
	/// </summary>
	[GeneratedRegex(@"<option\s+value=""(?<uid>\d+)""[^>]*>\s*(?<address>[^<]+?)\s*</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the services and their next collection dates from the results table.
	/// </summary>
	[GeneratedRegex(@"<td>(?<date>[^<]*)</td>\s*<td>(?<service>[^<]*)</td>")]
	private static partial Regex BinDaysRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "page", _page },
				{ $"{_addressQuestion}_0_0", postcode },
				{ "callback", $$"""{"action":"ic","element":"{{_addressQuestion}}","data":0,"tableRow":-1}""" },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _formUrl,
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
			// Every search ends with this option, so without it the search didn't run
			if (!clientSideResponse.Content.Contains("My address was not found", StringComparison.Ordinal))
			{
				throw new InvalidOperationException("Unexpected address search page.");
			}

			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var uid = rawAddress.Groups["uid"].Value;

				// Exclude the "My address was not found" option
				if (uid == "0")
				{
					continue;
				}

				var address = new Address
				{
					Property = WebUtility.HtmlDecode(rawAddress.Groups["address"].Value),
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
		// Prepare client-side request for getting bin days
		if (clientSideResponse == null)
		{
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "page", _page },
				{ $"{_addressQuestion}_0_0", address.Postcode! },
				{ $"{_addressQuestion}_1_0", address.Uid! },
				{ "next", "Next" },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _formUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = requestBody,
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

			if (rawBinDays.Count == 0)
			{
				throw new InvalidOperationException("Unexpected collections page.");
			}

			// Iterate through each service, and add its date if the address has that collection
			Dictionary<string, DateOnly> dates = [];
			foreach (Match rawBinDay in rawBinDays)
			{
				// Every service is listed for every address, with a blank date if the address doesn't have it
				var rawDate = WebUtility.HtmlDecode(rawBinDay.Groups["date"].Value).Replace('\u00A0', ' ').Trim();

				if (rawDate == string.Empty)
				{
					continue;
				}

				var service = WebUtility.HtmlDecode(rawBinDay.Groups["service"].Value).Trim();

				// Parse the date (e.g. "Mon 28 Dec")
				dates.Add(service, DateUtilities.ParseDateInferringYear(rawDate, "ddd d MMM"));
			}

			if (dates.Count == 0)
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			// Iterate through each date, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var (service, date) in dates)
			{
				// Homes without recycling, such as older flats and homes on country roads, are exempt from using a black
				// bin, but the council doesn't say what they use instead
				var container = service switch
				{
					"Domestic" when dates.ContainsKey("Recycling") => "Domestic Bin",
					"Domestic" => "Domestic Other Container",
					_ => service,
				};

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = ProcessingUtilities.GetMatchingBins(_binTypes, container),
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
