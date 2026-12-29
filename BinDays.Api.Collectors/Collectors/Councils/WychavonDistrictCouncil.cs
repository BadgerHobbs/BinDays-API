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
/// Collector implementation for Wychavon District Council.
/// </summary>
internal sealed partial class WychavonDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Wychavon District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://selfservice.wychavon.gov.uk/wdcroundlookup/wdc_search.jsp");

	/// <inheritdoc/>
	public override string GovUkId => "wychavon";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for homes with wheelie bins.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ _generalWasteService ],
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling collection" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden waste collection" ],
		},
	];

	/// <summary>
	/// The list of bin types for homes that can't have wheelie bins, which use sacks instead.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _sackHomeBinTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ _generalWasteService ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Clear,
			Keys = [ "Recycling collection" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden waste collection" ],
		},
	];

	/// <summary>
	/// The service name for general waste collections.
	/// </summary>
	private const string _generalWasteService = "Non-recyclable waste collection";

	/// <summary>
	/// The format of the collection dates.
	/// </summary>
	private const string _dateFormat = "dddd dd/MM/yyyy";

	/// <summary>
	/// Regex for the services and their next two collections from the table rows.
	/// </summary>
	[GeneratedRegex(@"<td style=""width:40%"">\s*(?<service>[^<]+?)\s*<(?:(?!</tr>)[\s\S])*?<td style=""width:50%"">\s*<strong>\s*(?<firstCollection>[^<]*?)\s*</strong>\s*<br>\s*(?<secondCollection>[^<]*?)\s*<")]
	private static partial Regex BinDaysRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"https://selfservice.wychavon.gov.uk/sw2AddressLookupWS/jaxrs/PostCode?simple=T&pcode={postcode}&authority=WDC",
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
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in jsonDoc.RootElement.GetProperty("jArray").EnumerateArray())
			{
				// A postcode with no addresses returns a single entry with only a message
				if (rawAddress.TryGetProperty("norecsmsg", out _))
				{
					throw new AddressesNotFoundException(GovUkId, postcode);
				}

				var address = new Address
				{
					Property = rawAddress.GetProperty("Address_Short").GetString()!.Trim(),
					Postcode = postcode,
					Uid = rawAddress.GetProperty("UPRN").GetString()!,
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
				{ "alAddrsel", address.Uid! },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://selfservice.wychavon.gov.uk/wdcroundlookup/HandleSearchScreen",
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
			// Shown for properties that aren't homes, such as offices and libraries
			if (clientSideResponse.Content.Contains("Sorry, you can only search residential addresses.", StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// Every service has a row, even when it has no dates, so any other page is an error
			var rowCount = clientSideResponse.Content.Split("<tr>").Length - 1;
			if (rowCount == 0 || rawBinDays.Count != rowCount)
			{
				throw new InvalidOperationException("Unexpected bin collection details.");
			}

			// The page has the same labels for every home, but black sacks are collected weekly and black bins fortnightly.
			// Collections moved for a bank holiday can make the gap a few days longer or shorter.
			var generalWaste = rawBinDays.Single(rawBinDay => rawBinDay.Groups["service"].Value == _generalWasteService);
			var binTypes = _binTypes;
			if (generalWaste.Groups["firstCollection"].Length > 0 && generalWaste.Groups["secondCollection"].Length > 0)
			{
				var firstDate = DateUtilities.ParseDateExact(generalWaste.Groups["firstCollection"].Value, _dateFormat);
				var secondDate = DateUtilities.ParseDateExact(generalWaste.Groups["secondCollection"].Value, _dateFormat);

				if (secondDate.DayNumber - firstDate.DayNumber < 10)
				{
					binTypes = _sackHomeBinTypes;
				}
			}

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var matchedBins = ProcessingUtilities.GetMatchingBins(binTypes, rawBinDay.Groups["service"].Value);

				foreach (var collection in new[] { rawBinDay.Groups["firstCollection"].Value, rawBinDay.Groups["secondCollection"].Value })
				{
					// Dates are blank for addresses that aren't on a collection round, and garden waste is "Not applicable"
					// for homes that haven't signed up
					if (collection.Length == 0 || collection == "Not applicable")
					{
						continue;
					}

					var binDay = new BinDay
					{
						Date = DateUtilities.ParseDateExact(collection, _dateFormat),
						Address = address,
						Bins = matchedBins,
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
