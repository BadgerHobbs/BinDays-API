namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// Collector implementation for Maidstone Borough Council.
/// </summary>
internal sealed class MaidstoneBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Maidstone Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://maidstone.gov.uk/home/primary-services/bins-and-recycling");

	/// <inheritdoc/>
	public override string GovUkId => "maidstone";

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
			Keys = [ "Residual" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = new("Black & Orange", "#000000"),
			Keys = [ "Food" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "GardenWaste" ],
		},
		new()
		{
			Name = "Clinical Waste",
			Colour = BinColour.Yellow,
			Keys = [ "ClinicalWaste" ],
			Type = BinType.Sack,
		},
	];

	/// <summary>
	/// The names of the council's household collection services, each with its own columns in the collection lookup.
	/// </summary>
	private static readonly IReadOnlyCollection<string> _services =
	[
		"DomesticResidual",
		"DomesticRecycling",
		"DomesticFood",
		"CommunalResidual",
		"CommunalRecycling",
		"CommunalFood",
		"GardenWaste",
		"ClinicalWaste",
	];

	/// <summary>
	/// The base URL of the council's AchieveForms site.
	/// </summary>
	private const string _baseUrl = "https://my.maidstone.gov.uk";

	/// <summary>
	/// The URL of the council's bin day form, used to start the session.
	/// </summary>
	private const string _sessionUrl = $"{_baseUrl}/service/Find-your-bin-day";

	/// <summary>
	/// The URL of the council's Achieve Forms lookups.
	/// </summary>
	private const string _lookupUrl = $"{_baseUrl}/apibroker/runLookup";

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for starting the session
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _sessionUrl,
				Method = "GET",
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting the lookup token
		else if (clientSideResponse.RequestId == 1)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = AchieveFormsUtilities.CreateLookupTokenRequest(_baseUrl, clientSideResponse),
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting addresses
		else if (clientSideResponse.RequestId == 2)
		{
			var (cookies, lookupToken) = AchieveFormsUtilities.GetLookupSession(clientSideResponse);

			var requestBody = $$"""
			{
				"formValues": {
					"Section 1": {
						"postcode": { "value": "{{postcode}}" }
					}
				}
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = $"{_lookupUrl}?id=5a0032c96c6cf&lookupContextToken={lookupToken}",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.ApplicationJson },
					{ "cookie", cookies },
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
		else if (clientSideResponse.RequestId == 3)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var rawAddresses = jsonDoc.RootElement
				.GetProperty("integration")
				.GetProperty("transformed")
				.GetProperty("select_data");

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in rawAddresses.EnumerateArray())
			{
				var uid = rawAddress.GetProperty("value").GetString()!;

				// Skip the "I cannot find my address" option
				if (uid == "0")
				{
					continue;
				}

				var address = new Address
				{
					Property = rawAddress.GetProperty("label").GetString()!.Trim(),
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
		// Prepare client-side request for starting the session
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _sessionUrl,
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the lookup token
		else if (clientSideResponse.RequestId == 1)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = AchieveFormsUtilities.CreateLookupTokenRequest(_baseUrl, clientSideResponse),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the collection dates
		else if (clientSideResponse.RequestId == 2)
		{
			var (cookies, lookupToken) = AchieveFormsUtilities.GetLookupSession(clientSideResponse);

			var requestBody = $$"""
			{
				"formValues": {
					"Section 1": {
						"AddressUPRN": { "value": "{{address.Uid}}" }
					}
				}
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = $"{_lookupUrl}?id=654b7b6478deb&lookupContextToken={lookupToken}",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.ApplicationJson },
					{ "cookie", cookies },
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
		else if (clientSideResponse.RequestId == 3)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var rawProperty = jsonDoc.RootElement
				.GetProperty("integration")
				.GetProperty("transformed")
				.GetProperty("rows_data")
				.GetProperty(address.Uid!);

			// Iterate through each service, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var service in _services)
			{
				var nextCollectionDate = rawProperty.GetProperty($"{service}_NextCollectionDate").GetString();

				// Skip services the property doesn't have
				if (string.IsNullOrWhiteSpace(nextCollectionDate))
				{
					continue;
				}

				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, service);

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(nextCollectionDate, "dd MMM yyyy"),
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
