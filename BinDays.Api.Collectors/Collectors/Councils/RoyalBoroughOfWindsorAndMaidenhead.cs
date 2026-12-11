namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for the Royal Borough of Windsor and Maidenhead.
/// </summary>
internal sealed partial class RoyalBoroughOfWindsorAndMaidenhead : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Royal Borough of Windsor and Maidenhead";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.rbwm.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "windsor-and-maidenhead";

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
			Colour = BinColour.Black,
			Keys = [ "Refuse Collection Service" ],
		},
		new()
		{
			Name = "Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling Collection Service" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden Waste Collection Service" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Grey,
			Keys = [ "Recycling Collection Service" ],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// Regex for parsing addresses and UPRNs from the address table.
	/// </summary>
	[GeneratedRegex(@"<tr>\s*<td>(?<address>[^<]+)</td>\s*<td>\s*<a href=""\?uprn=(?<uid>[^""]+)""", RegexOptions.Singleline)]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for parsing bin collection service rows from the schedule table.
	/// </summary>
	[GeneratedRegex(@"<tr>\s*<td>(?<service>[^<]+)</td>\s*<td>(?<date>[^<]+)</td>\s*</tr>", RegexOptions.Singleline)]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// Regex for the normal and revised collection days of each row in the holiday collection changes table.
	/// </summary>
	[GeneratedRegex(@"<tr>\s*<td>\w+ (?<normal>\d{1,2} \w+ \d{4})</td>\s*<td>\w+ (?<revised>\d{1,2} \w+ \d{4})</td>\s*</tr>")]
	private static partial Regex RevisedCollectionDayRegex();

	/// <summary>
	/// Regex for the heading of the Christmas changes table, and the notes between the heading and the table.
	/// </summary>
	[GeneratedRegex(@"<h3>(?<heading>Christmas[^<]*)</h3>(?<notes>.*?)<table", RegexOptions.Singleline)]
	private static partial Regex ChristmasNoticeRegex();

	/// <summary>
	/// Regex for removing ordinal suffixes from dates.
	/// </summary>
	[GeneratedRegex(@"(?<=\d)(st|nd|rd|th)", RegexOptions.IgnoreCase)]
	private static partial Regex OrdinalSuffixRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var requestUrl = $"https://forms.rbwm.gov.uk/bincollections?postcode={postcode}";
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = requestUrl,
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
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var uid = rawAddress.Groups["uid"].Value.Trim();
				var property = WebUtility.HtmlDecode(rawAddress.Groups["address"].Value).Trim();

				var address = new Address
				{
					Property = property,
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
		// Prepare client-side request for getting the holiday collection changes
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://www.rbwm.gov.uk/environment-and-waste/recycling-and-rubbish/find-your-bin-collection-day",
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
			var rawRevisedCollectionDays = RevisedCollectionDayRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each changed collection day, and pair its normal date with its revised date
			var revisedCollectionDays = new List<string>();
			foreach (Match rawRevisedCollectionDay in rawRevisedCollectionDays)
			{
				revisedCollectionDays.Add($"{rawRevisedCollectionDay.Groups["normal"].Value}>{rawRevisedCollectionDay.Groups["revised"].Value}");
			}

			var notice = ParseChristmasNotice(clientSideResponse.Content, rawRevisedCollectionDays);

			var requestUrl = $"https://forms.rbwm.gov.uk/bincollections?uprn={address.Uid!}";
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = requestUrl,
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "revisedCollectionDays", string.Join(';', revisedCollectionDays) },
						{ NoticeUtilities.MetadataKey, NoticeUtilities.ToMetadataValue(notice) },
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
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<(string Service, BinDay BinDay)>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value.Trim();
				var collectionDate = rawBinDay.Groups["date"].Value.Trim();
				var cleanedDate = OrdinalSuffixRegex().Replace(collectionDate, string.Empty);

				var date = DateUtilities.ParseDateExact(cleanedDate, "d MMMM yyyy");
				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, service);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = matchedBinTypes,
				};

				binDays.Add((service, binDay));
			}

			// Holiday changes are only published on the council's website, so each collection on a normal day is moved
			// to its revised day. Each service is normally collected on the same weekday, so a service listed on more
			// than one weekday means the lookup already has the revised days, and they are left as listed.
			var isRevisedInLookup = binDays
				.GroupBy(binDay => binDay.Service)
				.Any(service => service.Select(binDay => binDay.BinDay.Date.DayOfWeek).Distinct().Count() > 1);

			if (!isRevisedInLookup)
			{
				var revisedCollectionDays = new Dictionary<DateOnly, DateOnly>();
				foreach (var revisedCollectionDay in clientSideResponse.Options.Metadata["revisedCollectionDays"].Split(';', StringSplitOptions.RemoveEmptyEntries))
				{
					var revisedCollectionDayParts = revisedCollectionDay.Split('>', 2);
					var normal = DateUtilities.ParseDateExact(revisedCollectionDayParts[0], "d MMMM yyyy");
					revisedCollectionDays[normal] = DateUtilities.ParseDateExact(revisedCollectionDayParts[1], "d MMMM yyyy");
				}

				binDays = [.. binDays.Select(binDay => revisedCollectionDays.TryGetValue(binDay.BinDay.Date, out var revised)
					? (binDay.Service, new BinDay { Date = revised, Address = address, Bins = binDay.BinDay.Bins })
					: binDay)];
			}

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
	/// Parses the heading and notes of the Christmas changes table as a notice, if the page has them.
	/// </summary>
	/// <param name="content">The find your bin collection day page.</param>
	/// <param name="rawRevisedCollectionDays">The rows of the table.</param>
	/// <returns>The notice, or null if the page has no Christmas changes or they don't say which Christmas they are for.</returns>
	private static Notice? ParseChristmasNotice(string content, MatchCollection rawRevisedCollectionDays)
	{
		var match = ChristmasNoticeRegex().Match(content);

		// The table's dates say which Christmas the notes are for, so without it there is no notice
		if (!match.Success || rawRevisedCollectionDays.Count == 0)
		{
			return null;
		}

		// The notice applies from the first collection the table moves, until the last revised collection
		var from = rawRevisedCollectionDays.Min(rawRevisedCollectionDay => DateUtilities.ParseDateExact(rawRevisedCollectionDay.Groups["normal"].Value, "d MMMM yyyy"));
		var until = rawRevisedCollectionDays.Max(rawRevisedCollectionDay => DateUtilities.ParseDateExact(rawRevisedCollectionDay.Groups["revised"].Value, "d MMMM yyyy"));

		var html = $"<p>{match.Groups["heading"].Value}</p>{match.Groups["notes"].Value}";

		return NoticeUtilities.CreateNotice(html, new("https://www.rbwm.gov.uk/environment-and-waste/recycling-and-rubbish/find-your-bin-collection-day"), until, from);
	}
}
