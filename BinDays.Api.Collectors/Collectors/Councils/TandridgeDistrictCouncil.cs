namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;

/// <summary>
/// Collector implementation for Tandridge District Council.
/// </summary>
internal sealed class TandridgeDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Tandridge District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://tdcws01.tandridge.gov.uk/TDCWebAppsPublic/tfaBranded/408");

	/// <inheritdoc/>
	public override string GovUkId => "tandridge";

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
			Keys = [ "Domestic Waste Collection Service" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling Collection Service" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food Waste Collection Service" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden Waste Collection Service" ],
		},
		new()
		{
			Name = "Textiles, Batteries & Small Electricals",
			Colour = BinColour.Any,
			Keys = [ "Electricals and textiles" ],
			Type = BinType.Bag,
		},
	];

	/// <summary>
	/// The base URL for the council's web services.
	/// </summary>
	private const string _baseUrl = "https://tdcws01.tandridge.gov.uk/TDCWebAppsPublic";

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			// Alternatives 1, 3 and 6 are approved, alternative and provisional addresses
			var requestBody = $"""
			<?xml version="1.0" encoding="utf-8"?>
			<soap12:Envelope xmlns:soap12="http://www.w3.org/2003/05/soap-envelope">
				<soap12:Body>
					<SearchByAllAddressDetails xmlns="http://www.tandridge.gov.uk/Webservices/">
						<SearchPostCode>{postcode}</SearchPostCode>
						<sSearchAlternatives>1,3,6</sSearchAlternatives>
					</SearchByAllAddressDetails>
				</soap12:Body>
			</soap12:Envelope>
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/WebServices/wsLLPGSearch2018/LLPGQuery_v2_3.asmx",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", "application/soap+xml" },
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
			XNamespace xmlNamespace = "http://www.tandridge.gov.uk/Webservices/";
			var result = XDocument.Parse(clientSideResponse.Content)
				.Descendants(xmlNamespace + "SearchByAllAddressDetailsResult")
				.Single();

			// A failed search has an error number, and may also have no addresses
			if (result.Element(xmlNamespace + "Errors")!.Element(xmlNamespace + "ErrNo")!.Value != "0")
			{
				throw new InvalidOperationException("The council's address search returned an error.");
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			var seenUprns = new HashSet<string>();
			foreach (var record in result.Descendants(xmlNamespace + "BS7666Format"))
			{
				// A property is listed again for each of its alternative names, so only keep the first
				var uprn = record.Element(xmlNamespace + "UPRN")!.Value;
				if (!seenUprns.Add(uprn))
				{
					continue;
				}

				string[] addressParts =
				[
					record.Element(xmlNamespace + "Organisation")!.Value.Trim(),
					record.Element(xmlNamespace + "HouseAddress")!.Value.Trim(),
					record.Element(xmlNamespace + "Locality")!.Value.Trim(),
					record.Element(xmlNamespace + "Town")!.Value.Trim(),
					record.Element(xmlNamespace + "PostTown")!.Value.Trim(),
				];

				// The town and post town are often the same
				var address = new Address
				{
					Property = string.Join(", ", addressParts.Where(part => part.Length > 0).Distinct()),
					Postcode = postcode,
					Uid = uprn,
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
			var requestBody = $$"""
			{
				"UPRN": "{{address.Uid}}"
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_baseUrl}/TDCMiddleware/RESTAPI/WhiteSpaceAPI/GetCompleteRecordByUPRN",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.ApplicationJson },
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
			using var jsonDocument = JsonDocument.Parse(clientSideResponse.Content);
			var result = jsonDocument.RootElement;

			if (!result.GetProperty("SuccessFlag").GetBoolean())
			{
				var errorDescription = result.GetProperty("ErrorDescription").GetString()!;

				if (errorDescription == "No results returned")
				{
					throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
				}

				throw new InvalidOperationException($"The council's collections lookup returned an error: {errorDescription}");
			}

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var rawBinDay in result.GetProperty("lstCollections").EnumerateArray())
			{
				var service = rawBinDay.GetProperty("Service").GetString()!.Trim();
				var date = DateUtilities.ParseDateExact(
					rawBinDay.GetProperty("Date").GetString()!,
					"dd/MM/yyyy HH:mm:ss"
				);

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
