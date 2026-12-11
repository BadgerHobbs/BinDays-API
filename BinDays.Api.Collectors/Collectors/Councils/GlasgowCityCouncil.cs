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
/// Collector implementation for Glasgow City Council.
/// </summary>
internal sealed partial class GlasgowCityCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Glasgow City Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.glasgow.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "glasgow";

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
			Colour = BinColour.Green,
			Keys = [ "greenBin.gif" ],
		},
		new()
		{
			Name = "Paper, Card & Cardboard Recycling",
			Colour = BinColour.Blue,
			Keys = [ "blueBin.gif" ],
		},
		new()
		{
			Name = "Plastics, Cans & Cartons Recycling",
			Colour = BinColour.Grey,
			Keys = [ "greyBin.gif" ],
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Purple,
			Keys = [ "purpleBin.gif" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "foodBin.gif" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "brownBin.gif" ],
		},
	];

	/// <summary>
	/// The address search URL.
	/// </summary>
	private const string _addressSearchUrl = "https://onlineservices.glasgow.gov.uk/forms/refuseandrecyclingcalendar/AddressSearch.aspx";

	/// <summary>
	/// Regex for extracting hidden form fields.
	/// </summary>
	[GeneratedRegex(@"<input(?=[^>]*(?:name|id)=[""'](?<name>__VIEWSTATE|__EVENTVALIDATION)[""'])(?=[^>]*value=[""'](?<value>[^""']*)[""'])[^>]*>", RegexOptions.IgnoreCase)]
	private static partial Regex HiddenFieldRegex();

	/// <summary>
	/// Regex for extracting selectable addresses.
	/// </summary>
	[GeneratedRegex(@"href=""javascript:__doPostBack\(&#39;(?<eventTarget>ctl00\$Application\$Addresses\$Select\d+)&#39;,&#39;&#39;\)""[^>]*>Select<\/a><\/td><td>(?<address>[^<]+)<\/td>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for extracting the UPRN from the calendar page.
	/// </summary>
	[GeneratedRegex(@"UPRN=(?<uprn>\d+)")]
	private static partial Regex UprnRegex();

	/// <summary>
	/// Regex for extracting the next month navigation argument from the calendar page.
	/// </summary>
	[GeneratedRegex(@"__doPostBack\('ctl00\$Application\$Calendar','(?<arg>V\d+)'\)[^""]*""[^>]*title=""Go to the next month""")]
	private static partial Regex NextMonthArgRegex();

	/// <summary>
	/// Regex for extracting calendar day cells with title attributes.
	/// </summary>
	[GeneratedRegex(@"<td title=""(?<date>[^""]+)""[^>]*>(?<content>(?:(?!<\/td>).)*)<\/td>", RegexOptions.Singleline)]
	private static partial Regex CalendarCellRegex();

	/// <summary>
	/// Regex for extracting bin image filenames from calendar cell content.
	/// </summary>
	[GeneratedRegex(@"\.\./Images/Bins/(?<image>[^""]+)""")]
	private static partial Regex BinImageInCellRegex();

	/// <summary>
	/// Regex for removing the "today is" prefix from title text.
	/// </summary>
	[GeneratedRegex(@"^today is\s+", RegexOptions.IgnoreCase)]
	private static partial Regex TodayPrefixRegex();

	/// <summary>
	/// The council's page of festive collection changes.
	/// </summary>
	private const string _festiveChangesUrl = "https://www.glasgow.gov.uk/festivewaste";

	/// <summary>
	/// The bin each bin type on the festive changes page is for, e.g. "Green Bin".
	/// </summary>
	private static readonly IReadOnlyDictionary<string, string> _festiveBinTypes = new Dictionary<string, string>
	{
		{ "Green Bin", "General Waste" },
		{ "Blue Bin", "Paper, Card & Cardboard Recycling" },
		{ "Grey Bin", "Plastics, Cans & Cartons Recycling" },
		{ "Purple Bin", "Glass Recycling" },
		{ "Brown Bin", "Garden Waste" },
	};

	/// <summary>
	/// Regex for each table of changed collection dates on the festive changes page.
	/// </summary>
	[GeneratedRegex(@"<table[^>]*>(?:(?!</table>).)*?New Date.*?</table>", RegexOptions.Singleline)]
	private static partial Regex FestiveChangesTableRegex();

	/// <summary>
	/// Regex for the bin type and date cells of each row in a festive changes table, e.g. "Green Bin" followed by pairs
	/// of current and new dates.
	/// </summary>
	[GeneratedRegex(@"<tr>\s*<td>(?<binType>[^<]+)</td>(?<cells>(?:\s*<td>[^<]*</td>)+)\s*</tr>")]
	private static partial Regex FestiveChangeRowRegex();

	/// <summary>
	/// Regex for the text of each cell in a festive changes row.
	/// </summary>
	[GeneratedRegex(@"<td>(?<cell>[^<]*)</td>")]
	private static partial Regex TableCellRegex();

	/// <summary>
	/// Regex for a date in a festive changes cell, e.g. "25 December 2026" in "Friday 25 December 2026". The weekday is
	/// skipped, and cells such as "N/A" don't match.
	/// </summary>
	[GeneratedRegex(@"^[A-Za-z]+ (?<date>\d{1,2} [A-Za-z]+ \d{4})$")]
	private static partial Regex FestiveDateRegex();

	/// <summary>
	/// Regex for runs of whitespace, including non-breaking spaces.
	/// </summary>
	[GeneratedRegex(@"(?:\s|&nbsp;)+")]
	private static partial Regex WhitespaceRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for loading the address search form
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _addressSearchUrl,
				Method = "GET",
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for searching addresses
		else if (clientSideResponse.RequestId == 1)
		{
			var viewState = GetHiddenFieldValue(clientSideResponse.Content, "__VIEWSTATE");
			var eventValidation = GetHiddenFieldValue(clientSideResponse.Content, "__EVENTVALIDATION");

			var clientSideRequest = CreateAddressSearchRequest(2, postcode, viewState, eventValidation);

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 2)
		{
			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var address = new Address
				{
					Property = WebUtility.HtmlDecode(rawAddress.Groups["address"].Value).Trim(),
					Postcode = postcode,
					Uid = rawAddress.Groups["eventTarget"].Value.Trim(),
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
		// Prepare client-side request for getting the festive collection changes
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _festiveChangesUrl,
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for loading the address search form
		else if (clientSideResponse.RequestId == 1)
		{
			// The changes page is optional, so a failed request just means no changes are applied
			var changedCollections = clientSideResponse.IsSuccessStatusCode
				? ParseChangedCollections(clientSideResponse.Content)
				: [];

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _addressSearchUrl,
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "changedCollections", string.Join(';', changedCollections.Select(collection => $"{collection.Current:yyyy-MM-dd}>{collection.BinName}>{collection.New:yyyy-MM-dd}")) },
						{ NoticeUtilities.MetadataKey, NoticeUtilities.ToMetadataValue(CreateNotice(changedCollections)) },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for searching addresses
		else if (clientSideResponse.RequestId == 2)
		{
			var viewState = GetHiddenFieldValue(clientSideResponse.Content, "__VIEWSTATE");
			var eventValidation = GetHiddenFieldValue(clientSideResponse.Content, "__EVENTVALIDATION");

			var clientSideRequest = CreateAddressSearchRequest(3, address.Postcode!, viewState, eventValidation, clientSideResponse.Options.Metadata);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for selecting the address
		else if (clientSideResponse.RequestId == 3)
		{
			var viewState = GetHiddenFieldValue(clientSideResponse.Content, "__VIEWSTATE");
			var eventValidation = GetHiddenFieldValue(clientSideResponse.Content, "__EVENTVALIDATION");

			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "__EVENTTARGET", address.Uid! },
				{ "__VIEWSTATE", viewState },
				{ "__EVENTVALIDATION", eventValidation },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 4,
				Url = _addressSearchUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = requestBody,
				Options = new ClientSideOptions
				{
					Metadata = clientSideResponse.Options.Metadata,
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process current month calendar and prepare next month request
		else if (clientSideResponse.RequestId == 4)
		{
			var uprn = UprnRegex().Match(clientSideResponse.Content).Groups["uprn"].Value;
			var nextMonthArg = NextMonthArgRegex().Match(clientSideResponse.Content).Groups["arg"].Value;
			var viewState = GetHiddenFieldValue(clientSideResponse.Content, "__VIEWSTATE");
			var eventValidation = GetHiddenFieldValue(clientSideResponse.Content, "__EVENTVALIDATION");

			var currentMonthEntries = ParseCalendarEntries(clientSideResponse.Content);

			// Encode current month entries as "date=image;date=image;..." for next request metadata
			var metadataParts = new List<string>();
			foreach (var (date, image) in currentMonthEntries)
			{
				metadataParts.Add($"{date}={image}");
			}

			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "__EVENTTARGET", "ctl00$Application$Calendar" },
				{ "__EVENTARGUMENT", nextMonthArg },
				{ "__VIEWSTATE", viewState },
				{ "__EVENTVALIDATION", eventValidation },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 5,
				Url = $"https://onlineservices.glasgow.gov.uk/forms/refuseandrecyclingcalendar/CollectionsCalendar.aspx?UPRN={uprn}",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = requestBody,
				Options = new ClientSideOptions
				{
					Metadata = new(clientSideResponse.Options.Metadata)
					{
						{ "binDays", string.Join(";", metadataParts) },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process next month calendar and combine with current month bin days
		else if (clientSideResponse.RequestId == 5)
		{
			// Decode current month entries from metadata ("date=image;date=image;...")
			var previousEntries = new List<(string Date, string Image)>();
			foreach (var entry in clientSideResponse.Options.Metadata["binDays"].Split(';', StringSplitOptions.RemoveEmptyEntries))
			{
				var separatorIdx = entry.IndexOf('=');
				previousEntries.Add((entry[..separatorIdx], entry[(separatorIdx + 1)..]));
			}

			var nextMonthEntries = ParseCalendarEntries(clientSideResponse.Content);

			// Iterate through all entries and create bin day objects
			var binDays = new List<(string Image, BinDay BinDay)>();
			foreach (var (dateString, image) in previousEntries)
			{
				var date = DateUtilities.ParseDateExact(dateString, "dddd, dd MMMM yyyy");
				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, image);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = matchedBins,
				};

				binDays.Add((image, binDay));
			}

			foreach (var (dateString, image) in nextMonthEntries)
			{
				var date = DateUtilities.ParseDateExact(dateString, "dddd, dd MMMM yyyy");
				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, image);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = matchedBins,
				};

				binDays.Add((image, binDay));
			}

			binDays = ApplyChangedCollections(binDays, address, clientSideResponse.Options.Metadata["changedCollections"]);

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
	/// Creates a client-side request for postcode address search.
	/// </summary>
	private static ClientSideRequest CreateAddressSearchRequest(int requestId, string postcode, string viewState, string eventValidation, Dictionary<string, string>? metadata = null)
	{
		var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
		{
			{ "__VIEWSTATE", viewState },
			{ "__EVENTVALIDATION", eventValidation },
			{ "ctl00$Application$Addresses$Search", postcode },
			{ "ctl00$Application$Addresses$ImageButton.x", "80" },
			{ "ctl00$Application$Addresses$ImageButton.y", "18" },
		});

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
			Url = _addressSearchUrl,
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
			},
			Body = requestBody,
			Options = new ClientSideOptions
			{
				Metadata = metadata ?? [],
			},
		};

		return clientSideRequest;
	}

	/// <summary>
	/// Gets the value of a hidden field from the HTML.
	/// </summary>
	private static string GetHiddenFieldValue(string content, string fieldName)
	{
		var hiddenFields = HiddenFieldRegex().Matches(content)!;

		// Iterate through each hidden field to find the requested field
		foreach (Match hiddenField in hiddenFields)
		{
			var name = hiddenField.Groups["name"].Value;
			if (name == fieldName)
			{
				return hiddenField.Groups["value"].Value;
			}
		}

		throw new InvalidOperationException($"Hidden field '{fieldName}' was not found.");
	}

	/// <summary>
	/// Parses calendar day entries from the HTML, returning date and bin image filename pairs.
	/// </summary>
	private static IReadOnlyCollection<(string Date, string Image)> ParseCalendarEntries(string html)
	{
		var entries = new List<(string Date, string Image)>();

		// Iterate through each calendar day cell to extract bin collection data
		foreach (Match cellMatch in CalendarCellRegex().Matches(html)!)
		{
			var rawDate = cellMatch.Groups["date"].Value.Trim();
			var content = cellMatch.Groups["content"].Value;
			var imageMatches = BinImageInCellRegex().Matches(content)!;

			if (imageMatches.Count == 0)
			{
				continue;
			}

			var dateString = TodayPrefixRegex().Replace(rawDate, string.Empty);

			// Iterate through each bin image in the cell
			foreach (Match imageMatch in imageMatches)
			{
				entries.Add((dateString, imageMatch.Groups["image"].Value.Trim()));
			}
		}

		return [.. entries];
	}

	/// <summary>
	/// A bin collection the council moves for Christmas or New Year.
	/// </summary>
	/// <param name="Current">The current collection date.</param>
	/// <param name="BinName">The name of the bin moved.</param>
	/// <param name="New">The new collection date.</param>
	private sealed record ChangedCollection(DateOnly Current, string BinName, DateOnly New);

	/// <summary>
	/// Parses the changed collections from the council's festive changes page.
	/// </summary>
	/// <remarks>
	/// Each row has a bin type followed by pairs of current and new dates, with their years. Pairs without dates, such
	/// as "N/A", and bin types that aren't known are skipped.
	/// </remarks>
	/// <param name="content">The festive changes page.</param>
	/// <returns>The changed collections.</returns>
	private static List<ChangedCollection> ParseChangedCollections(string content)
	{
		content = WhitespaceRegex().Replace(content, " ");

		var changedCollections = new List<ChangedCollection>();
		foreach (Match festiveChangesTable in FestiveChangesTableRegex().Matches(content))
		{
			foreach (Match festiveChangeRow in FestiveChangeRowRegex().Matches(festiveChangesTable.Value))
			{
				var binType = festiveChangeRow.Groups["binType"].Value.Trim();

				var binName = _festiveBinTypes.FirstOrDefault(festiveBinType => binType.Equals(festiveBinType.Key, StringComparison.OrdinalIgnoreCase)).Value;
				if (binName == null)
				{
					continue;
				}

				var dates = TableCellRegex().Matches(festiveChangeRow.Groups["cells"].Value)
					.Select(cell => FestiveDateRegex().Match(cell.Groups["cell"].Value.Trim()))
					.ToList();

				for (var i = 0; i + 1 < dates.Count; i += 2)
				{
					if (!dates[i].Success || !dates[i + 1].Success)
					{
						continue;
					}

					changedCollections.Add(new(
						DateUtilities.ParseDateExact(dates[i].Groups["date"].Value, "d MMMM yyyy"),
						binName,
						DateUtilities.ParseDateExact(dates[i + 1].Groups["date"].Value, "d MMMM yyyy")
					));
				}
			}
		}

		return changedCollections;
	}

	/// <summary>
	/// Applies the changed collections carried in the metadata to the bin days.
	/// </summary>
	/// <remarks>
	/// Changes are only published on the council's website, so each bin due on a current date is moved to its new date.
	/// Each bin is normally collected on the same weekday, so a bin listed on more than one weekday means the calendar
	/// already has the new dates, and they are left as listed.
	/// </remarks>
	/// <param name="binDays">The bin days, with the bin image each is for.</param>
	/// <param name="address">The address.</param>
	/// <param name="rawChangedCollections">The changed collections, e.g. "2026-12-25>General Waste>2026-12-22;...".</param>
	/// <returns>The bin days with the changes applied.</returns>
	private static List<(string Image, BinDay BinDay)> ApplyChangedCollections(List<(string Image, BinDay BinDay)> binDays, Address address, string rawChangedCollections)
	{
		var isChangedInCalendar = binDays
			.GroupBy(binDay => binDay.Image)
			.Any(bin => bin.Select(binDay => binDay.BinDay.Date.DayOfWeek).Distinct().Count() > 1);

		if (isChangedInCalendar)
		{
			return binDays;
		}

		var changedCollections = new Dictionary<(DateOnly Current, string BinName), DateOnly>();
		foreach (var rawChangedCollection in rawChangedCollections.Split(';', StringSplitOptions.RemoveEmptyEntries))
		{
			var changedCollectionParts = rawChangedCollection.Split('>', 3);
			changedCollections[(DateUtilities.ParseDateExact(changedCollectionParts[0], "yyyy-MM-dd"), changedCollectionParts[1])] = DateUtilities.ParseDateExact(changedCollectionParts[2], "yyyy-MM-dd");
		}

		return [.. binDays.Select(binDay =>
		{
			var newDate = binDay.BinDay.Bins
				.Select(bin => changedCollections.TryGetValue((binDay.BinDay.Date, bin.Name), out var changed) ? changed : (DateOnly?)null)
				.FirstOrDefault(changed => changed != null);

			return newDate is { } date
				? (binDay.Image, new BinDay { Date = date, Address = address, Bins = binDay.BinDay.Bins })
				: binDay;
		})];
	}

	/// <summary>
	/// Creates the notice saying the dates shown include the council's festive changes.
	/// </summary>
	/// <remarks>
	/// The changes are already applied to the dates shown, so they aren't listed, as a listed change from a current
	/// date would read as a further change to a date that has already moved.
	/// </remarks>
	/// <param name="changedCollections">The changed collections.</param>
	/// <returns>The notice, or null if there are no changes.</returns>
	private static Notice? CreateNotice(List<ChangedCollection> changedCollections)
	{
		if (changedCollections.Count == 0)
		{
			return null;
		}

		return NoticeUtilities.CreateNotice(
			"<p>Some collection days change over Christmas and New Year.</p><p>The dates shown already include these changes.</p>",
			new(_festiveChangesUrl),
			changedCollections.Max(changedCollection => changedCollection.New)
		);
	}
}
