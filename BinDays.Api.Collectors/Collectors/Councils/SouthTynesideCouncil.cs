namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for South Tyneside Council.
/// </summary>
internal sealed partial class SouthTynesideCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "South Tyneside Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.southtyneside.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "south-tyneside";

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.HandledByCollector;

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = [ "Household" ],
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling (blue)" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Recycling (green)" ],
		},
	];

	/// <summary>
	/// The South Tyneside AJAX library endpoint URL.
	/// </summary>
	private const string _ajaxLibraryUrl = "https://www.southtyneside.gov.uk/apiserver/ajaxlibrary";

	/// <summary>
	/// The council's page of Christmas collection changes.
	/// </summary>
	private const string _christmasChangesUrl = "https://www.southtyneside.gov.uk/article/32055/Christmas-bin-collections-2026";

	/// <summary>
	/// Regex for the normal and new collection dates of each changed row in the Christmas changes table, e.g. "Friday
	/// 25 December 2026 (Christmas Day)" and "Monday 28 December 2026". The weekday is skipped, as the council's
	/// weekdays aren't always right, and rows with "No change" don't match.
	/// </summary>
	[GeneratedRegex(@"<td>[A-Za-z]+ (?<normal>\d{1,2} [A-Za-z]+ \d{4})[^<]*</td>\s*<td>[A-Za-z]+ (?<revised>\d{1,2} [A-Za-z]+ \d{4})[^<]*</td>")]
	private static partial Regex ChangedCollectionDayRegex();

	/// <summary>
	/// Regex for runs of whitespace, including non-breaking spaces.
	/// </summary>
	[GeneratedRegex(@"(?:\s|&nbsp;)+")]
	private static partial Regex WhitespaceRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var requestBody = $$"""
			{
				"id": "1",
				"method": "stc.common.snippets.getAddressList",
				"params": {
					"postcode": "{{postcode}}"
				}
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _ajaxLibraryUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.ApplicationJson },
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
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var rawAddresses = jsonDoc.RootElement.GetProperty("result").GetProperty("ReturnedList");

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in rawAddresses.EnumerateArray())
			{
				var uprn = rawAddress.GetProperty("UPRN").GetString()!.Trim();
				var fullAddress = rawAddress.GetProperty("Address").GetString()!.Trim();
				var shortAddress = rawAddress.GetProperty("ShortAddress").GetString()!.Trim();

				// Uid format: "uprn;fullAddress"
				var address = new Address
				{
					Property = shortAddress,
					Postcode = postcode,
					Uid = $"{uprn};{fullAddress}",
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
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 1)
		{
			// The changes page is optional, so a failed request just means no changes are applied
			var changedCollectionDays = clientSideResponse.IsSuccessStatusCode
				? ParseChangedCollectionDays(clientSideResponse.Content)
				: [];

			// Uid format: "uprn;fullAddress"
			var uidParts = address.Uid!.Split(';', 2);
			var addressCode = $"{uidParts[0]}|{uidParts[1]}";

			var requestBody = $$"""
			{
				"id": "1",
				"method": "stc.waste.collections.getDates",
				"params": {
					"addresscode": "{{addressCode}}"
				}
			}
			""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _ajaxLibraryUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.ApplicationJson },
				},
				Body = requestBody,
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "changedCollectionDays", string.Join(';', changedCollectionDays.Select(day => $"{day.Normal:yyyy-MM-dd}>{day.Revised:yyyy-MM-dd}")) },
						{ NoticeUtilities.MetadataKey, NoticeUtilities.ToMetadataValue(CreateNotice(changedCollectionDays)) },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 2)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var rawMonthlyCollections = jsonDoc.RootElement.GetProperty("result").GetProperty("SortedCollections");

			var binDays = new List<(string Service, BinDay BinDay)>();
			foreach (var rawMonthlyCollection in rawMonthlyCollections.EnumerateArray())
			{
				var rawCollections = rawMonthlyCollection.GetProperty("Collections");

				// Iterate through each bin day, and create a new bin day object
				foreach (var rawCollection in rawCollections.EnumerateArray())
				{
					var service = rawCollection.GetProperty("Type").GetString()!.Trim();
					var collectionDate = rawCollection.GetProperty("DateString").GetString()!.Trim();

					var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, service);

					var binDay = new BinDay
					{
						Date = DateUtilities.ParseDateExact(collectionDate, "dd MMMM yyyy"),
						Address = address,
						Bins = matchedBins,
					};

					binDays.Add((service, binDay));
				}
			}

			binDays = ApplyChangedCollectionDays(binDays, address, clientSideResponse.Options.Metadata["changedCollectionDays"]);

			var notice = NoticeUtilities.GetFromMetadata(clientSideResponse);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays.Select(binDay => binDay.BinDay)),
				Notices = notice != null ? [notice] : null,
			};

			return getBinDaysResponse;
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// A collection the council moves for Christmas or New Year.
	/// </summary>
	/// <param name="Normal">The normal collection date.</param>
	/// <param name="Revised">The new collection date.</param>
	private sealed record ChangedCollectionDay(DateOnly Normal, DateOnly Revised);

	/// <summary>
	/// Parses the changed collection days from the council's Christmas changes page.
	/// </summary>
	/// <param name="content">The changes page.</param>
	/// <returns>The changed collection days.</returns>
	private static List<ChangedCollectionDay> ParseChangedCollectionDays(string content)
	{
		content = WhitespaceRegex().Replace(content, " ");

		var changedCollectionDays = new List<ChangedCollectionDay>();
		foreach (Match rawChangedCollectionDay in ChangedCollectionDayRegex().Matches(content))
		{
			changedCollectionDays.Add(new(
				DateUtilities.ParseDateExact(rawChangedCollectionDay.Groups["normal"].Value, "d MMMM yyyy"),
				DateUtilities.ParseDateExact(rawChangedCollectionDay.Groups["revised"].Value, "d MMMM yyyy")
			));
		}

		return changedCollectionDays;
	}

	/// <summary>
	/// Applies the changed collection days carried in the metadata to the bin days.
	/// </summary>
	/// <remarks>
	/// Changes are only published on the council's website, so each collection on a normal day is moved to its new day,
	/// once. Each service is normally collected on the same weekday, so a service listed on more than one weekday means
	/// the lookup already has the new days, and they are left as listed.
	/// </remarks>
	/// <param name="binDays">The bin days, with the service each is for.</param>
	/// <param name="address">The address.</param>
	/// <param name="rawChangedCollectionDays">The changed collection days, e.g. "2026-12-25>2026-12-28;...".</param>
	/// <returns>The bin days with the changes applied.</returns>
	private static List<(string Service, BinDay BinDay)> ApplyChangedCollectionDays(List<(string Service, BinDay BinDay)> binDays, Address address, string rawChangedCollectionDays)
	{
		var isRevisedInLookup = binDays
			.GroupBy(binDay => binDay.Service)
			.Any(service => service.Select(binDay => binDay.BinDay.Date.DayOfWeek).Distinct().Count() > 1);

		if (isRevisedInLookup)
		{
			return binDays;
		}

		var changedCollectionDays = new Dictionary<DateOnly, DateOnly>();
		foreach (var rawChangedCollectionDay in rawChangedCollectionDays.Split(';', StringSplitOptions.RemoveEmptyEntries))
		{
			var changedCollectionDayParts = rawChangedCollectionDay.Split('>', 2);
			changedCollectionDays[DateUtilities.ParseDateExact(changedCollectionDayParts[0], "yyyy-MM-dd")] = DateUtilities.ParseDateExact(changedCollectionDayParts[1], "yyyy-MM-dd");
		}

		return [.. binDays.Select(binDay => changedCollectionDays.TryGetValue(binDay.BinDay.Date, out var revised)
			? (binDay.Service, new BinDay { Date = revised, Address = address, Bins = binDay.BinDay.Bins })
			: binDay)];
	}

	/// <summary>
	/// Creates the notice saying the dates shown include the council's Christmas changes.
	/// </summary>
	/// <remarks>
	/// The changes are already applied to the dates shown, so they aren't listed, as a listed change from a normal day
	/// would read as a further change to a date that has already moved.
	/// </remarks>
	/// <param name="changedCollectionDays">The changed collection days.</param>
	/// <returns>The notice, or null if there are no changes.</returns>
	private static Notice? CreateNotice(List<ChangedCollectionDay> changedCollectionDays)
	{
		if (changedCollectionDays.Count == 0)
		{
			return null;
		}

		return NoticeUtilities.CreateNotice(
			"<p>Some collection days change over Christmas and New Year.</p><p>The dates shown already include these changes.</p>",
			new(_christmasChangesUrl),
			changedCollectionDays.Max(changedCollectionDay => changedCollectionDay.Revised)
		);
	}
}
