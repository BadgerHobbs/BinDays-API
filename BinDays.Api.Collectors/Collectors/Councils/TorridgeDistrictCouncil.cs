namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Torridge District Council.
/// </summary>
internal sealed partial class TorridgeDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Torridge District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.torridge.gov.uk/forms/firmstep/wastecalendar.html");

	/// <inheritdoc/>
	public override string GovUkId => "torridge";

	/// <summary>
	/// Regex to parse the bin schedule string, e.g. "Refuse: Today then every alternate Mon".
	/// </summary>
	[GeneratedRegex(@"^([^:]+):\s*(.*?)\s*then", RegexOptions.IgnoreCase)]
	private static partial Regex BinScheduleRegex();

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes = [
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Refuse" ],
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "GardenBin" ],
		},
	];

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Step 1: Get form
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://torridgedc-self.achieveservice.com/service/My_property_information",
				Method = "GET",
			};

			return new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest
			};
		}

		// Step 2: Get lookup token
		if (clientSideResponse.RequestId == 1)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = AchieveFormsUtilities.CreateLookupTokenRequest("https://torridgedc-self.achieveservice.com", clientSideResponse),
			};

			return getAddressesResponse;
		}

		// Step 3: Get Addresses using lookup token and Postcode
		if (clientSideResponse.RequestId == 2)
		{
			var (requestCookies, lookupToken) = AchieveFormsUtilities.GetLookupSession(clientSideResponse);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = $"https://torridgedc-self.achieveservice.com/apibroker/runLookup?id=5a3aefaf052d9&lookupContextToken={lookupToken}",
				Method = "POST",
				Headers = new()
				{
					{ "cookie", requestCookies },
				},
				Body = JsonSerializer.Serialize(new
				{
					formValues = new
					{
						Search = new
						{
							postcode_search = new
							{
								value = postcode,
							},
						},
					},
				}),
			};

			return new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest
			};
		}

		// Step 4: Process Addresses from Response
		if (clientSideResponse.RequestId == 3)
		{
			// Parse response content as JSON object, failing early if the structure is wrong.
			var responseJson = JsonDocument.Parse(clientSideResponse.Content).RootElement;
			var rawAddresses = responseJson.GetProperty("integration").GetProperty("transformed").GetProperty("rows_data");

			// Iterate through each address object
			var addresses = new List<Address>();
			foreach (var property in rawAddresses.EnumerateObject())
			{
				var addressData = property.Value;
				var address = new Address
				{
					Property = addressData.GetProperty("display").GetString(),
					Postcode = postcode,
					Uid = addressData.GetProperty("uprn").GetString(),
				};

				addresses.Add(address);
			}

			return new GetAddressesResponse
			{
				Addresses = [.. addresses],
			};
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <inheritdoc/>
	public GetBinDaysResponse GetBinDays(Address address, ClientSideResponse? clientSideResponse)
	{
		// Step 1: Get form
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://torridgedc-self.achieveservice.com/service/My_property_information",
				Method = "GET",
			};

			return new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest
			};
		}

		// Step 2: Get lookup token
		if (clientSideResponse.RequestId == 1)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = AchieveFormsUtilities.CreateLookupTokenRequest("https://torridgedc-self.achieveservice.com", clientSideResponse),
			};

			return getBinDaysResponse;
		}

		// Step 3: Get Bin Days using lookup token and UPRN
		if (clientSideResponse.RequestId == 2)
		{
			var (requestCookies, lookupToken) = AchieveFormsUtilities.GetLookupSession(clientSideResponse);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = $"https://torridgedc-self.achieveservice.com/apibroker/runLookup?id=6583107397653&lookupContextToken={lookupToken}",
				Method = "POST",
				Headers = new()
				{
					{ "cookie", requestCookies },
				},
				Body = JsonSerializer.Serialize(new
				{
					formValues = new
					{
						Search = new
						{
							postcode_search = new { value = address.Postcode },
							yourAddress = new { value = address.Uid },
							uprn = new { value = address.Uid },
						},
					},
				}),
			};

			return new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest
			};
		}

		// Step 4: Process Bin Days from Response
		if (clientSideResponse.RequestId == 3)
		{
			// Parse response content as JSON object, failing early if the structure is wrong.
			var responseJson = JsonDocument.Parse(clientSideResponse.Content).RootElement;

			var rawBinDayData = responseJson
				.GetProperty("integration")
				.GetProperty("transformed")
				.GetProperty("rows_data")
				.GetProperty("0");

			var binDays = new List<BinDay>();

			// Iterate through each collection entry (e.g. Round1, Round2)
			foreach (var property in rawBinDayData.EnumerateObject())
			{
				var scheduleString = property.Value.GetString();
				var match = BinScheduleRegex().Match(scheduleString!);

				var binKey = match.Groups[1].Value.Trim();
				var datePart = match.Groups[2].Value.Split('(')[0].Trim();

				// Skip if no date as optional garden waste
				if (string.IsNullOrEmpty(datePart))
				{
					continue;
				}

				// e.g. "Today", "Tomorrow", or "Wed 16 Jul".
				var collectionDate = DateUtilities.ParseRelativeDateOrInferYear(datePart, "ddd d MMM");

				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, binKey);

				if (matchedBins.Count != 0)
				{
					binDays.Add(new BinDay
					{
						Date = collectionDate,
						Address = address,
						Bins = [.. matchedBins],
					});
				}
			}

			return new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays),
			};
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}
}
