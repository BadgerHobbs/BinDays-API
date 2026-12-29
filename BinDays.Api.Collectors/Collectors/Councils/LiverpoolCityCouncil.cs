namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Liverpool City Council.
/// </summary>
internal sealed partial class LiverpoolCityCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Liverpool City Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.liverpool.gov.uk/bins-and-recycling/bin-collections/");

	/// <inheritdoc/>
	public override string GovUkId => "liverpool";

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
			Name = "Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Green" ],
		},
		new()
		{
			Name = "Household Waste",
			Colour = BinColour.Purple,
			Keys = [ "Refuse" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "Food" ],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// Regex for the bin collections from the data table elements.
	/// </summary>
	[GeneratedRegex(@"<tr\s*>\s*<th\s+scope\s*=\s*""row""\s*>\s*<span[^>]*>\s*(?<binType>[^<]+?)\s*</span>\s*</th>\s*(?<datesHtml>(?:<td[^>]*>\s*<div[^>]*>\s*.*?s*</div>\s*</td>\s*)+)\s*</tr>")]
	private static partial Regex BinCollectionsRegex();

	/// <summary>
	/// Regex for the bin dates from the collection string.
	/// </summary>
	[GeneratedRegex(@"<div class=""bindate"">(?<date>.*?)</div>")]
	private static partial Regex BinDatesRegex();

	/// <summary>
	/// Regex for removing the st|nd|rd|th from the date part
	/// </summary>
	[GeneratedRegex(@"(?<=\d)(st|nd|rd|th)")]
	private static partial Regex CollectionDateRegex();

	/// <summary>
	/// Regex for the dates between which green bins aren't collected, from the hidden fields on the council's page.
	/// </summary>
	[GeneratedRegex(@"name=""GreenBin(?<field>From|To)Date"" type=""hidden"" value=""(?<date>[^""]*)""")]
	private static partial Regex GreenBinBreakRegex();

	/// <summary>
	/// Regex for the communal bins table, which gives how often bins are collected but no dates.
	/// </summary>
	[GeneratedRegex(@"<caption>Your communal bin collections:</caption>.*?</table>", RegexOptions.Singleline)]
	private static partial Regex CommunalBinsRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var requestUrl = $"https://www.liverpool.gov.uk/Address/getAddressesByPostcode/?postcode={postcode}";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = requestUrl,
				Method = "GET",
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 1)
		{
			// Parse response content as JSON array
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			// Iterate through each address json, and create a new address object
			var addresses = new List<Address>();
			foreach (var addressElement in jsonDoc.RootElement.EnumerateArray())
			{
				var property = addressElement.GetProperty("addressLines").GetString();
				var uprn = addressElement.GetProperty("uprn").GetString();

				var address = new Address
				{
					Property = property?.Trim(),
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
		// Prepare client-side request for getting the dates of the green bin winter break
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://www.liverpool.gov.uk/bins-and-recycling/bin-collections/",
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 1)
		{
			// Green bin dates are only left out during the winter break when the break's dates are sent
			var breakDates = GreenBinBreakRegex().Matches(clientSideResponse.Content)
				.ToDictionary(match => match.Groups["field"].Value, match => Uri.EscapeDataString(match.Groups["date"].Value));

			var requestUrl = $"https://www.liverpool.gov.uk/Bins/BinDatesTable?UPRN={address.Uid}&HideGreenBin=False&GreenBinFromDate={breakDates["From"]}&GreenBinToDate={breakDates["To"]}";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = requestUrl,
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 2)
		{
			// Get bin collections from response, leaving out communal bins as they have no dates
			var datedCollections = CommunalBinsRegex().Replace(clientSideResponse.Content, string.Empty);
			var rawBinCollections = BinCollectionsRegex().Matches(datedCollections);

			// Iterate through each bin collection, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinCollection in rawBinCollections)
			{
				var binType = rawBinCollection.Groups["binType"].Value;
				var datesHtml = rawBinCollection.Groups["datesHtml"].Value;

				// Get bin dates from the collection
				var rawBinDates = BinDatesRegex().Matches(datesHtml);

				// Iterate through each bin date, and create a new bin day object
				foreach (Match rawBinDate in rawBinDates)
				{
					var dateString = rawBinDate.Groups["date"].Value;

					// Strip the st|nd|rd|th and remove day of the week
					dateString = CollectionDateRegex().Replace(dateString, "").Split(",").Last().Trim();

					// Parse the date
					var date = DateUtilities.ParseRelativeDateOrInferYear(dateString, "d MMMM");

					// Get matching bin types from the type using the keys
					var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, binType);

					var binDay = new BinDay
					{
						Date = date,
						Address = address,
						Bins = matchedBinTypes,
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
