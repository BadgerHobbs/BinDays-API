namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for North Tyneside Council.
/// </summary>
internal sealed partial class NorthTynesideCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "North Tyneside Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.northtyneside.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "north-tyneside";

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "Household Waste",
			Colour = BinColour.Green,
			Keys = [ "Household", "General" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Grey,
			Keys = [ "Recycling" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Purple,
			Keys = [ "Food" ],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// The council's page of bank holiday collection changes.
	/// </summary>
	private const string _bankHolidayChangesUrl = "https://www.northtyneside.gov.uk/household-rubbish-and-recycling/household-bin-collections/bank-holiday-bin-collections";

	/// <summary>
	/// Regex for the addresses from the data.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>[^""]*)""[^>]*>(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for each holiday on the bank holiday changes page that has a table of changed collections, e.g.
	/// "Christmas week 2026".
	/// </summary>
	[GeneratedRegex(@"<h3>(?<heading>[^<]+)</h3>\s*<table>(?<table>.*?)</table>", RegexOptions.Singleline)]
	private static partial Regex HolidayChangesRegex();

	/// <summary>
	/// Regex for the usual day, bin type and changed day of each row in a holiday's table, e.g. "Friday 25 December",
	/// "General Waste (green bin)" and "Sunday 27 December". The usual day is struck through, a day may leave out its
	/// year, and a table without a bin type column moves every bin due that day.
	/// </summary>
	[GeneratedRegex(@"<tr>\s*<td>(?:<s>)?(?<usual>(?:Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday) \d{1,2} (?:January|February|March|April|May|June|July|August|September|October|November|December)(?<usualYear> \d{4})?)(?:</s>)?</td>\s*(?:<td>(?<binType>[^<]+)</td>\s*)?<td>(?<changed>(?:Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday) \d{1,2} (?:January|February|March|April|May|June|July|August|September|October|November|December)(?<changedYear> \d{4})?)</td>")]
	private static partial Regex ChangedCollectionDayRegex();

	/// <summary>
	/// Regex for the bin days from the data.
	/// </summary>
	[GeneratedRegex(@"<li class=""waste-collection__day[^""]*"">[\s\S]*?datetime=""(?<date>[^""]+)""[\s\S]*?waste-collection__day--type"">\s*(?<service>[^<]+)\s*<[\s\S]*?waste-collection__day--colour")]
	private static partial Regex BinDaysRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		var formattedPostcode = ProcessingUtilities.FormatPostcode(postcode);

		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var encodedPostcode = Uri.EscapeDataString(formattedPostcode);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"https://www.northtyneside.gov.uk/waste-collection-schedule/find?postcode={encodedPostcode}",
				Method = "GET",
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		else if (clientSideResponse.RequestId == 1)
		{
			// Process addresses from response
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var uid = rawAddress.Groups["uid"].Value.Trim();

				if (string.IsNullOrWhiteSpace(uid))
				{
					continue;
				}

				var address = new Address
				{
					Property = rawAddress.Groups["address"].Value.Trim(),
					Postcode = formattedPostcode,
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

		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <inheritdoc/>
	public GetBinDaysResponse GetBinDays(Address address, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the bank holiday collection changes
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _bankHolidayChangesUrl,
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

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"https://www.northtyneside.gov.uk/waste-collection-schedule/view/{address.Uid}",
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "changedCollectionDays", string.Join(';', changedCollectionDays.Select(day => $"{day.Usual:yyyy-MM-dd}>{string.Join(',', day.BinNames)}>{day.Changed:yyyy-MM-dd}")) },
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
		else if (clientSideResponse.RequestId == 2)
		{
			// Process bin days from response
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<(string Service, BinDay BinDay)>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value.Trim();
				var dateString = rawBinDay.Groups["date"].Value.Trim();

				var date = DateUtilities.ParseDateExact(dateString, "yyyy-MM-dd");

				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, service);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = matchedBins,
				};

				binDays.Add((service, binDay));
			}

			// Bank holiday changes are only published on the council's website, so each bin due on a usual day is moved
			// to the changed day the council gives for its bin type. Each service is normally collected on the same
			// weekday, so a service listed on more than one weekday means the lookup already has the changed days, and
			// they are left as listed.
			var isChangedInLookup = binDays
				.GroupBy(binDay => binDay.Service)
				.Any(service => service.Select(binDay => binDay.BinDay.Date.DayOfWeek).Distinct().Count() > 1);

			if (!isChangedInLookup)
			{
				var changedCollectionDays = new List<(DateOnly Usual, string[] BinNames, DateOnly Changed)>();
				foreach (var changedCollectionDay in clientSideResponse.Options.Metadata["changedCollectionDays"].Split(';', StringSplitOptions.RemoveEmptyEntries))
				{
					var changedCollectionDayParts = changedCollectionDay.Split('>', 3);
					changedCollectionDays.Add((
						DateUtilities.ParseDateExact(changedCollectionDayParts[0], "yyyy-MM-dd"),
						changedCollectionDayParts[1].Split(',', StringSplitOptions.RemoveEmptyEntries),
						DateUtilities.ParseDateExact(changedCollectionDayParts[2], "yyyy-MM-dd")
					));
				}

				// A change without bin names moves every bin due that day
				binDays = [.. binDays.Select(binDay =>
				{
					var change = changedCollectionDays.FirstOrDefault(changedCollectionDay =>
						changedCollectionDay.Usual == binDay.BinDay.Date
						&& (changedCollectionDay.BinNames.Length == 0
							|| binDay.BinDay.Bins.Any(bin => changedCollectionDay.BinNames.Contains(bin.Name))));

					if (change == default)
					{
						return binDay;
					}

					return (binDay.Service, new BinDay { Date = change.Changed, Address = address, Bins = binDay.BinDay.Bins });
				})];
			}

			var notice = NoticeUtilities.GetFromMetadata(clientSideResponse);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays.Select(binDay => binDay.BinDay)),
				Notices = notice != null ? [notice] : null,
			};

			return getBinDaysResponse;
		}

		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// A collection the council moves for a bank holiday.
	/// </summary>
	/// <param name="Holiday">The holiday's heading, e.g. "Christmas week 2026".</param>
	/// <param name="UsualText">The usual day as the council writes it.</param>
	/// <param name="BinTypeText">The bin type as the council writes it, or null if the change moves every bin.</param>
	/// <param name="ChangedText">The changed day as the council writes it.</param>
	/// <param name="Usual">The usual collection date.</param>
	/// <param name="BinNames">The names of the bins the change moves, or none if it moves every bin.</param>
	/// <param name="Changed">The changed collection date.</param>
	private sealed record ChangedCollectionDay(string Holiday, string UsualText, string? BinTypeText, string ChangedText, DateOnly Usual, IReadOnlyCollection<string> BinNames, DateOnly Changed);

	/// <summary>
	/// Parses the changed collection days from the bank holiday changes page.
	/// </summary>
	/// <remarks>
	/// A day without a year takes the year nearest today that puts it on the weekday the council gives. A row for a bin
	/// type that matches none of the bins is skipped, rather than guessing which bins it means.
	/// </remarks>
	/// <param name="content">The bank holiday changes page.</param>
	/// <returns>Each changed collection with its holiday, usual day, bins and changed day.</returns>
	private List<ChangedCollectionDay> ParseChangedCollectionDays(string content)
	{
		var changedCollectionDays = new List<ChangedCollectionDay>();

		foreach (Match holidayChanges in HolidayChangesRegex().Matches(content))
		{
			var holiday = holidayChanges.Groups["heading"].Value.Replace("&nbsp;", " ").Trim();

			foreach (Match changedCollectionDay in ChangedCollectionDayRegex().Matches(holidayChanges.Groups["table"].Value))
			{
				var usualText = changedCollectionDay.Groups["usual"].Value;
				var changedText = changedCollectionDay.Groups["changed"].Value;

				var usual = changedCollectionDay.Groups["usualYear"].Success
					? DateUtilities.ParseDateExact(usualText, "dddd d MMMM yyyy")
					: DateUtilities.ParseDateInferringYear(usualText, "dddd d MMMM");

				var changed = changedCollectionDay.Groups["changedYear"].Success
					? DateUtilities.ParseDateExact(changedText, "dddd d MMMM yyyy")
					: DateUtilities.ParseDateInferringYear(changedText, "dddd d MMMM");

				string? binTypeText = null;
				IReadOnlyCollection<string> binNames = [];

				if (changedCollectionDay.Groups["binType"].Success)
				{
					binTypeText = changedCollectionDay.Groups["binType"].Value.Trim();
					binNames = [.. ProcessingUtilities.GetMatchingBins(_binTypes, binTypeText).Select(bin => bin.Name)];

					if (binNames.Count == 0)
					{
						continue;
					}
				}

				changedCollectionDays.Add(new(holiday, usualText, binTypeText, changedText, usual, binNames, changed));
			}
		}

		return changedCollectionDays;
	}

	/// <summary>
	/// Creates the notice listing the council's changed collection days.
	/// </summary>
	/// <param name="changedCollectionDays">The changed collection days.</param>
	/// <returns>The notice, or null if there are no changes.</returns>
	private static Notice? CreateNotice(List<ChangedCollectionDay> changedCollectionDays)
	{
		if (changedCollectionDays.Count == 0)
		{
			return null;
		}

		var lines = new List<string> { "Bank holiday bin collections" };
		foreach (var changedCollectionDay in changedCollectionDays)
		{
			var collections = changedCollectionDay.BinTypeText ?? "Collections";
			lines.Add($"{changedCollectionDay.Holiday}: {collections} due on {changedCollectionDay.UsualText} will be collected on {changedCollectionDay.ChangedText}.");
		}

		lines.Add("If your collection day is not listed, put your bin out on your usual day.");

		return NoticeUtilities.CreateNotice(
			string.Join("<br>", lines),
			new(_bankHolidayChangesUrl),
			changedCollectionDays.Max(changedCollectionDay => changedCollectionDay.Changed),
			changedCollectionDays.Min(changedCollectionDay => changedCollectionDay.Usual)
		);
	}
}
