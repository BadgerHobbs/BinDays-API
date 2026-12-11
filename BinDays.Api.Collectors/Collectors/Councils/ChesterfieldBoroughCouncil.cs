namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Chesterfield Borough Council.
/// </summary>
internal sealed partial class ChesterfieldBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Chesterfield Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.chesterfield.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "chesterfield";

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "General waste" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "Food waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden waste" ],
		},
	];

	/// <summary>
	/// The council's page of Christmas and New Year collection changes.
	/// </summary>
	private const string _christmasChangesUrl = "https://www.chesterfield.gov.uk/living-here/christmas-in-chesterfield/christmas-waste-and-recycling";

	/// <summary>
	/// Regex for the table of residential collection changes on the Christmas changes page, the first on the page.
	/// </summary>
	[GeneratedRegex(@"<span>Residential properties</span>.*?</table>", RegexOptions.Singleline)]
	private static partial Regex ResidentialChangesTableRegex();

	/// <summary>
	/// Regex for the usual and revised collection days of each changed row in the table of collection changes, e.g.
	/// "Monday 21 December" and "Saturday 19 December". Rows with "no change" are not matched.
	/// </summary>
	[GeneratedRegex(@"<td>(?<usual>\w+ \d{1,2} \w+)</td>\s*<td>(?<revised>\w+ \d{1,2} \w+)</td>")]
	private static partial Regex RevisedCollectionDayRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var parameters = $$"""
			{
				"postCode": "{{postcode}}"
			}
			""";

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateActionRequest("getAddressListFromPostCode", parameters, 1, []),
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 1)
		{
			// The addresses are returned as a JSON string within the JSON response
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			using var addressesJsonDoc = JsonDocument.Parse(GetReturnValue(jsonDoc).GetString()!);
			var rawAddresses = addressesJsonDoc.RootElement.EnumerateArray();

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in rawAddresses)
			{
				var address = new Address
				{
					Property = rawAddress.GetProperty("label").GetString()!.Trim(),
					Postcode = postcode,
					Uid = rawAddress.GetProperty("value").GetString()!,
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
		// Prepare client-side request for getting the Christmas collection changes
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _christmasChangesUrl,
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days, carrying the Christmas collection changes through
		else if (clientSideResponse.RequestId == 1)
		{
			// The page is only there over the festive period, so there are no changes when it is missing
			var revisedCollectionDays = new List<string>();
			if (clientSideResponse.IsSuccessStatusCode)
			{
				var residentialChangesTable = ResidentialChangesTableRegex().Match(clientSideResponse.Content).Value;

				// Iterate through each changed collection day, and pair its usual date with its revised date
				foreach (Match rawRevisedCollectionDay in RevisedCollectionDayRegex().Matches(residentialChangesTable))
				{
					// The table has no years, so the weekday picks the year
					var usual = DateUtilities.ParseDateInferringYear(rawRevisedCollectionDay.Groups["usual"].Value, "dddd d MMMM");
					var revised = DateUtilities.ParseDateInferringYear(rawRevisedCollectionDay.Groups["revised"].Value, "dddd d MMMM");

					revisedCollectionDays.Add($"{usual:yyyy-MM-dd}>{revised:yyyy-MM-dd}");
				}
			}

			var parameters = $$"""
			{
				"propertyUprn": "{{address.Uid}}",
				"executedFrom": "Main Website"
			}
			""";

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateActionRequest("getServicesByUPRN", parameters, 2, new()
				{
					{ "revisedCollectionDays", string.Join(';', revisedCollectionDays) },
				}),
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 2)
		{
			var revisedCollectionDays = new Dictionary<DateOnly, DateOnly>();
			foreach (var revisedCollectionDay in clientSideResponse.Options.Metadata["revisedCollectionDays"].Split(';', StringSplitOptions.RemoveEmptyEntries))
			{
				var revisedCollectionDayParts = revisedCollectionDay.Split('>', 2);
				var usual = DateUtilities.ParseDateExact(revisedCollectionDayParts[0], "yyyy-MM-dd");
				revisedCollectionDays[usual] = DateUtilities.ParseDateExact(revisedCollectionDayParts[1], "yyyy-MM-dd");
			}

			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var rawServices = GetReturnValue(jsonDoc).GetProperty("reducedServices").EnumerateArray();

			// Iterate through each service, and create a new bin day object
			var binDays = new List<BinDay>();
			var isChanged = false;
			foreach (var rawService in rawServices)
			{
				// Services without a scheduled collection (e.g. garden waste without a subscription) have no task
				if (!rawService.TryGetProperty("firstServiceTask", out var rawTask))
				{
					continue;
				}

				var service = rawService.GetProperty("cbcFriendlyServiceName").GetString()!;
				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, service);

				// On the day of a collection it is the last collection rather than the next, so both are needed
				foreach (var instance in new[] { "lastInstance", "nextInstance" })
				{
					if (!rawTask.TryGetProperty(instance, out var rawInstance))
					{
						continue;
					}

					// Dates are in UTC, and the next collection is midnight UK time (e.g. "2026-10-18T23:00:00.000Z" for 19 October)
					var utcDate = DateTime.ParseExact(
						rawInstance.GetProperty("currentScheduledDate").GetString()!,
						"yyyy-MM-dd'T'HH:mm:ss.fff'Z'",
						CultureInfo.InvariantCulture,
						DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal
					);
					var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(utcDate, "Europe/London"));

					// The council publishes its Christmas changes as a table on its website, and its system keeps the
					// usual date until it reschedules the collection, so move a collection that is still on its usual
					// date (the original scheduled date) to its revised day. A collection the council has already
					// rescheduled is left as it is, so it is never moved twice.
					var originalDate = DateOnly.FromDateTime(DateTime.Parse(
						rawInstance.GetProperty("originalScheduledDate").GetString()!,
						CultureInfo.InvariantCulture,
						DateTimeStyles.AdjustToUniversal
					));

					if (date == originalDate && revisedCollectionDays.TryGetValue(date, out var revisedDate))
					{
						date = revisedDate;
						isChanged = true;
					}

					var binDay = new BinDay
					{
						Date = date,
						Address = address,
						Bins = matchedBinTypes,
					};

					binDays.Add(binDay);
				}
			}

			Notice? notice = null;
			if (isChanged)
			{
				notice = NoticeUtilities.CreateNotice(
					"<p>Some collection days change over Christmas and New Year.</p><p>The dates shown already include these changes.</p>",
					new(_christmasChangesUrl),
					revisedCollectionDays.Values.Max()
				);
			}

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays),
				Notices = notice != null ? [notice] : null,
			};

			return getBinDaysResponse;
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// Creates the client-side request for calling a method of the council's collection days component.
	/// </summary>
	private static ClientSideRequest CreateActionRequest(string method, string parameters, int requestId, Dictionary<string, string> metadata)
	{
		var message = $$"""
		{
			"actions": [
				{
					"descriptor": "aura://ApexActionController/ACTION$execute",
					"params": {
						"classname": "CBC_VE_CollectionDays",
						"method": "{{method}}",
						"params": {{parameters}}
					}
				}
			]
		}
		""";

		var context = """
		{
			"mode": "PROD",
			"app": "c:cbc_VE_CollectionDaysLO"
		}
		""";

		var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
		{
			{ "message", message },
			{ "aura.context", context },
			{ "aura.token", "null" },
		});

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
			Url = "https://myaccount.chesterfield.gov.uk/anonymous/aura",
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
			},
			Body = requestBody,
			Options = new ClientSideOptions
			{
				Metadata = metadata,
			},
		};

		return clientSideRequest;
	}

	/// <summary>
	/// Gets the value returned by the method from the response.
	/// </summary>
	private static JsonElement GetReturnValue(JsonDocument jsonDoc)
	{
		var returnValue = jsonDoc.RootElement.GetProperty("actions")[0].GetProperty("returnValue").GetProperty("returnValue");

		return returnValue;
	}
}
