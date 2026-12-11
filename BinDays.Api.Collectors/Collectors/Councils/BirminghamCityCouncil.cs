namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Birmingham City Council.
/// </summary>
internal sealed partial class BirminghamCityCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Birmingham City Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.birmingham.gov.uk/xfp/form/619");

	/// <inheritdoc/>
	public override string GovUkId => "birmingham";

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
			Name = "Rubbish",
			Colour = BinColour.Grey,
			Keys = [ "Rubbish", "Household Collection" ],
		},
		new()
		{
			Name = "Glass, Plastic & Metal Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Mixed recycling" ],
		},
		new()
		{
			Name = "Paper & Cardboard Recycling",
			Colour = BinColour.Green,
			Keys = [ "Mixed recycling" ],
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
			Keys = [ "Green Recycling" ],
		},
	];

	/// <summary>
	/// Regex for the session token value from an input field.
	/// </summary>
	[GeneratedRegex(@"name=""__token"" value=""([^""]+)""")]
	private static partial Regex TokenRegex();

	/// <summary>
	/// Regex for the addresses from the options elements.
	/// </summary>
	[GeneratedRegex(@"<option\s+value=""(?<uid>\d+)""[^>]*>\s*(?<address>.*?)\s*</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the bin days from the collection schedules table.
	/// </summary>
	[GeneratedRegex(@"<tr>\s*<th scope=""row"">(?<date>[^<]+)</th>\s*<td>(?<service>[^<]+)</td>")]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// Regex for the bin days from the fallback form data table.
	/// </summary>
	[GeneratedRegex(@"<tr>\s*<th>(?<service>[^<]+)</th>\s*<td>(?<date>[A-Za-z]{3} \d{2}/\d{2}/\d{4})</td>")]
	private static partial Regex FallbackBinDaysRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting token
		if (clientSideResponse == null)
		{
			// Prepare client-side request
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://www.birmingham.gov.uk/xfp/form/619",
				Method = "GET",
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting addresses
		else if (clientSideResponse.RequestId == 1)
		{
			// Get token from response
			var token = TokenRegex().Match(clientSideResponse.Content).Groups[1].Value;

			// Prepare client-side request
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{"__token", token},
				{"page", "491"},
				{"locale", "en_GB"},
				{"injectedParams", "{'formID': '619'}"},
				{"q1f8ccce1d1e2f58649b4069712be6879a839233f_0_0", postcode},
				{"callback", "{ 'action': 'ic', 'element': 'q1f8ccce1d1e2f58649b4069712be6879a839233f', 'data': 0, 'tableRow': -1 }"},
			});

			var requestHeaders = new Dictionary<string, string> {
				{"user-agent", Constants.UserAgent},
				{"content-type", Constants.FormUrlEncoded},
			};

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = "https://www.birmingham.gov.uk/xfp/form/619",
				Method = "POST",
				Headers = requestHeaders,
				Body = requestBody,
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 2)
		{
			// Get addresses from response
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var uid = rawAddress.Groups["uid"].Value;

				// Exclude placeholder/invalid options
				if (uid == "-1" || uid == "111111")
				{
					continue;
				}

				var address = new Address
				{
					Property = rawAddress.Groups["address"].Value,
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
			// Prepare client-side request
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"https://www.birmingham.gov.uk/info/50388/check_your_collection_day?postcode={address.Postcode}&uprn={address.Uid}",
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest
			};

			return getBinDaysResponse;
		}
		// Process bin days from response, or prepare client-side request for getting fallback token
		else if (clientSideResponse.RequestId == 1)
		{
			// The schedule page does not cover every property (e.g. many flats), so these fall back to the form
			if (clientSideResponse.Content.Contains("unable to find your rubbish collection schedule"))
			{
				// Prepare client-side request
				var clientSideRequest = new ClientSideRequest
				{
					RequestId = 2,
					Url = "https://www.birmingham.gov.uk/xfp/form/619",
					Method = "GET",
				};

				return new GetBinDaysResponse
				{
					NextClientSideRequest = clientSideRequest
				};
			}

			// Get bin days from response
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value;
				var collectionDate = rawBinDay.Groups["date"].Value;

				var date = DateUtilities.ParseDateInferringYear(collectionDate, "dddd dd MMMM");

				// Get matching bin types from the service using the keys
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
		// Prepare client-side request for getting fallback bin days
		else if (clientSideResponse.RequestId == 2)
		{
			// Get token from response
			var token = TokenRegex().Match(clientSideResponse.Content).Groups[1].Value;

			// Prepare client-side request
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{"__token", token},
				{"page", "491"},
				{"locale", "en_GB"},
				{"injectedParams", "{'formID': '619'}"},
				{"q1f8ccce1d1e2f58649b4069712be6879a839233f_0_0", address.Postcode!},
				{"q1f8ccce1d1e2f58649b4069712be6879a839233f_1_0", address.Uid!},
				{"next", "Next"},
			});

			var requestHeaders = new Dictionary<string, string> {
				{"user-agent", Constants.UserAgent},
				{"content-type", Constants.FormUrlEncoded},
			};

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = "https://www.birmingham.gov.uk/xfp/form/619",
				Method = "POST",
				Headers = requestHeaders,
				Body = requestBody,
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest
			};

			return getBinDaysResponse;
		}
		// Process fallback bin days from response
		else if (clientSideResponse.RequestId == 3)
		{
			// Get bin days from response
			var rawBinDays = FallbackBinDaysRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value;
				var collectionDate = rawBinDay.Groups["date"].Value;

				var date = DateUtilities.ParseDateExact(collectionDate, "ddd dd/MM/yyyy");

				// Get matching bin types from the service using the keys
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
