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
/// Collector implementation for North Lanarkshire Council.
/// </summary>
internal sealed partial class NorthLanarkshireCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "North Lanarkshire Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.northlanarkshire.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "north-lanarkshire";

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
			Keys = [ "General Waste" ],
		},
		new()
		{
			Name = "Paper and Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue-lidded Recycling Bin" ],
		},
		new()
		{
			Name = "Food and Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Food and Garden" ],
		},
		new()
		{
			Name = "Glass, Metals, Plastics and Cartons Recycling",
			Colour = BinColour.Green,
			Keys = [ "Glass, Metals, Plastics and Cartons" ],
		},
	];

	/// <summary>
	/// The URL of the bin collection dates page.
	/// </summary>
	private const string _binCollectionUrl = "https://www.northlanarkshire.gov.uk/bin-collection-dates";

	/// <summary>
	/// The AJAX URL for the address finder form.
	/// </summary>
	private const string _addressFinderAjaxUrl = "https://www.northlanarkshire.gov.uk/bin-collection-dates?element_parents=address_finder&ajax_form=1&_wrapper_format=drupal_ajax";

	/// <summary>
	/// The Drupal form ID for the address finder form.
	/// </summary>
	private const string _formId = "ace_bin_collection_dates_address_finder_form";

	/// <summary>
	/// The triggering element name for the postcode search button.
	/// </summary>
	private const string _postcodeSearchTrigger = "address_finder_postcode_search_button";

	/// <summary>
	/// Regex for the form build ID from the HTML response.
	/// </summary>
	[GeneratedRegex(@"name=""form_build_id""\s+value=""(?<formBuildId>[^""]+)""")]
	private static partial Regex FormBuildIdRegex();

	/// <summary>
	/// Regex for the addresses from the HTML response.
	/// </summary>
	[GeneratedRegex(@"<option\s+value=""(?<uid>[^""]*)""[^>]*>\s*(?<address>[^<]+)\s*</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the bin type sections from the HTML response.
	/// </summary>
	[GeneratedRegex(@"<div class=""waste-type-container[^""]*"">\s*<div>\s*<h3>(?<service>[^<]+)</h3>[\s\S]*?(?<dates>(?:\s*<p>\d{1,2}\s+[A-Za-z]+\s+\d{4}</p>\s*)+)[\s\S]*?</div>\s*</div>")]
	private static partial Regex BinTypeSectionRegex();

	/// <summary>
	/// Regex for the bin collection dates from the HTML response.
	/// </summary>
	[GeneratedRegex(@"<p>(?<date>\d{1,2}\s+[A-Za-z]+\s+\d{4})</p>")]
	private static partial Regex BinDateRegex();

	/// <summary>
	/// Regex for extracting JSON content from textarea-wrapped Drupal AJAX responses.
	/// </summary>
	[GeneratedRegex(@"^\s*<textarea>(?<content>[\s\S]*)</textarea>\s*$")]
	private static partial Regex DrupalAjaxTextareaRegex();

	/// <summary>
	/// The council's page of festive collection changes.
	/// </summary>
	private const string _festiveChangesUrl = "https://www.northlanarkshire.gov.uk/winter-services/festive-bin-collections-and-holiday-arrangements";

	/// <summary>
	/// The bin each bin type on the festive changes page is for, e.g. "Grey Bin (General Waste)".
	/// </summary>
	private static readonly IReadOnlyDictionary<string, string> _festiveBinTypes = new Dictionary<string, string>
	{
		{ "Grey Bin", "General Waste" },
		{ "Blue Bin", "Paper and Card Recycling" },
		{ "Green Lid Bin", "Glass, Metals, Plastics and Cartons Recycling" },
	};

	/// <summary>
	/// Regex for each table of collections moved from a public holiday, e.g. "Collections due on 25 December 2026".
	/// </summary>
	[GeneratedRegex(@"Collections due on (?<due>\d{1,2} [A-Za-z]+ \d{4})</p>\s*<table>(?<table>.*?)</table>", RegexOptions.Singleline)]
	private static partial Regex FestiveChangesTableRegex();

	/// <summary>
	/// Regex for the bin type and the day to present it of each row in a festive changes table, e.g. "Grey Bin (General
	/// Waste)" and "28 December" in "Monday 28 December". The weekday is skipped.
	/// </summary>
	[GeneratedRegex(@"<td>(?<binType>[^<]+)</td>\s*<td>[A-Za-z]+ (?<present>\d{1,2} [A-Za-z]+)[^<]*</td>")]
	private static partial Regex FestiveChangeRegex();

	/// <summary>
	/// Regex for the dates there are no food and garden waste collections between, e.g. "no food/garden (brown bin)
	/// collections between Monday 14 December 2026 and Sunday 10 January 2027".
	/// </summary>
	[GeneratedRegex(@"no food/garden \(brown bin\) collections between [A-Za-z]+ (?<from>\d{1,2} [A-Za-z]+ \d{4}) and [A-Za-z]+ (?<until>\d{1,2} [A-Za-z]+ \d{4})")]
	private static partial Regex FoodAndGardenSuspensionRegex();

	/// <summary>
	/// Regex for runs of whitespace, including non-breaking spaces.
	/// </summary>
	[GeneratedRegex(@"(?:\s|&nbsp;)+")]
	private static partial Regex WhitespaceRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _binCollectionUrl,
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
			var formBuildId = FormBuildIdRegex().Match(clientSideResponse.Content).Groups["formBuildId"].Value;
			var clientSideRequest = CreateAddressSearchRequest(2, postcode, formBuildId);

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		else if (clientSideResponse.RequestId == 2)
		{
			using var jsonDocument = ParseDrupalAjaxResponse(clientSideResponse.Content);

			var insertHtml = string.Empty;

			// Iterate through each command, and find the insert command data
			foreach (var command in jsonDocument.RootElement.EnumerateArray())
			{
				if (command.GetProperty("command").GetString() != "insert")
				{
					continue;
				}

				insertHtml = command.GetProperty("data").GetString()!;
				break;
			}

			var rawAddresses = AddressRegex().Matches(insertHtml)!;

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
		// Prepare client-side request for getting the bin collection dates page
		else if (clientSideResponse.RequestId == 1)
		{
			// The changes page is optional, so a failed request just means no changes are applied
			var festiveChanges = clientSideResponse.IsSuccessStatusCode
				? ParseFestiveChanges(clientSideResponse.Content)
				: new FestiveChanges([], null);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _binCollectionUrl,
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "changedCollections", string.Join(';', festiveChanges.ChangedCollections.Select(collection => $"{collection.Due:yyyy-MM-dd}>{collection.BinName}>{collection.Present:yyyy-MM-dd}")) },
						{ "foodAndGardenSuspension", festiveChanges.FoodAndGardenSuspension is { } suspension ? $"{suspension.From:yyyy-MM-dd}>{suspension.Until:yyyy-MM-dd}" : string.Empty },
						{ NoticeUtilities.MetadataKey, NoticeUtilities.ToMetadataValue(CreateNotice(festiveChanges)) },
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
			var formBuildId = FormBuildIdRegex().Match(clientSideResponse.Content).Groups["formBuildId"].Value;
			var postcode = address.Postcode!;
			var clientSideRequest = CreateAddressSearchRequest(3, postcode, formBuildId, clientSideResponse.Options.Metadata);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		else if (clientSideResponse.RequestId == 3)
		{
			var formBuildId = ExtractUpdatedFormBuildId(clientSideResponse.Content);
			var postcode = address.Postcode!;
			var selectedAddress = address.Uid!;

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 4,
				Url = _addressFinderAjaxUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
					{ "x-requested-with", Constants.XmlHttpRequest },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "address_finder_postcode_search_text", postcode },
					{ "address_finder[address_select][address_options]", selectedAddress },
					{ "form_build_id", formBuildId },
					{ "form_id", _formId },
					{ "_triggering_element_name", "address_finder_confirm_address_selection" },
					{ "_drupal_ajax", "1" },
				}),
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
		else if (clientSideResponse.RequestId == 4)
		{
			var formBuildId = ExtractUpdatedFormBuildId(clientSideResponse.Content);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 5,
				Url = _binCollectionUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "submit_address_selection", "Next" },
					{ "form_build_id", formBuildId },
					{ "form_id", _formId },
				}),
				Options = new ClientSideOptions
				{
					FollowRedirects = false,
					Metadata = clientSideResponse.Options.Metadata,
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		else if (clientSideResponse.RequestId == 5)
		{
			var redirectUrl = clientSideResponse.Headers["location"];

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 6,
				Url = redirectUrl,
				Method = "GET",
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
		else if (clientSideResponse.RequestId == 6)
		{
			var rawBinTypeSections = BinTypeSectionRegex().Matches(clientSideResponse.Content);

			var binDays = new List<(string Service, BinDay BinDay)>();
			foreach (Match rawBinTypeSection in rawBinTypeSections)
			{
				var service = rawBinTypeSection.Groups["service"].Value.Trim();
				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, service);
				var rawDates = BinDateRegex().Matches(rawBinTypeSection.Groups["dates"].Value);

				foreach (Match rawDate in rawDates)
				{
					var collectionDate = rawDate.Groups["date"].Value.Trim();

					var binDay = new BinDay
					{
						Date = DateUtilities.ParseDateExact(collectionDate, "d MMMM yyyy"),
						Address = address,
						Bins = matchedBins,
					};

					binDays.Add((service, binDay));
				}
			}

			binDays = ApplyFestiveChanges(binDays, address, clientSideResponse.Options.Metadata);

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
	/// Creates a client-side request for searching addresses by postcode.
	/// </summary>
	private static ClientSideRequest CreateAddressSearchRequest(int requestId, string postcode, string formBuildId, Dictionary<string, string>? metadata = null)
	{
		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
			Url = _addressFinderAjaxUrl,
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
				{ "x-requested-with", Constants.XmlHttpRequest },
			},
			Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "address_finder_postcode_search_text", postcode },
				{ "form_build_id", formBuildId },
				{ "form_id", _formId },
				{ "_triggering_element_name", _postcodeSearchTrigger },
				{ "_drupal_ajax", "1" },
			}),
			Options = new ClientSideOptions
			{
				Metadata = metadata ?? [],
			},
		};

		return clientSideRequest;
	}

	/// <summary>
	/// Extracts the updated form build ID from a Drupal AJAX response.
	/// </summary>
	private static string ExtractUpdatedFormBuildId(string content)
	{
		using var jsonDocument = ParseDrupalAjaxResponse(content);

		// Iterate through each command, and find the updated form build ID
		foreach (var command in jsonDocument.RootElement.EnumerateArray())
		{
			if (command.GetProperty("command").GetString() != "update_build_id")
			{
				continue;
			}

			return command.GetProperty("new").GetString()!;
		}

		throw new InvalidOperationException("No update_build_id command found in Drupal AJAX response.");
	}

	/// <summary>
	/// Parses a Drupal AJAX response into a JSON document.
	/// </summary>
	private static JsonDocument ParseDrupalAjaxResponse(string content)
	{
		var normalizedContent = content;
		var textareaMatch = DrupalAjaxTextareaRegex().Match(content);

		if (textareaMatch.Success)
		{
			normalizedContent = System.Net.WebUtility.HtmlDecode(textareaMatch.Groups["content"].Value);
		}

		return JsonDocument.Parse(normalizedContent);
	}

	/// <summary>
	/// A bin collection the council moves from a public holiday.
	/// </summary>
	/// <param name="Due">The public holiday the collection was due on.</param>
	/// <param name="BinName">The name of the bin moved.</param>
	/// <param name="Present">The day to present the bin instead.</param>
	private sealed record ChangedCollection(DateOnly Due, string BinName, DateOnly Present);

	/// <summary>
	/// The dates there are no food and garden waste collections between, inclusive.
	/// </summary>
	/// <param name="From">The first date with no food and garden waste collections.</param>
	/// <param name="Until">The last date with no food and garden waste collections.</param>
	private sealed record FoodAndGardenSuspension(DateOnly From, DateOnly Until);

	/// <summary>
	/// The council's festive changes.
	/// </summary>
	/// <param name="ChangedCollections">The changed collections.</param>
	/// <param name="FoodAndGardenSuspension">The food and garden waste suspension, or null if there is none.</param>
	private sealed record FestiveChanges(IReadOnlyCollection<ChangedCollection> ChangedCollections, FoodAndGardenSuspension? FoodAndGardenSuspension);

	/// <summary>
	/// Parses the festive changes from the council's festive changes page.
	/// </summary>
	/// <remarks>
	/// Each table is headed by the public holiday its collections were due on, with its year. The days to present
	/// bins have no year, so each is in whichever year puts it closest to that holiday, e.g. "Wednesday 30 December"
	/// for collections due on 1 January 2027 is in 2026. Bin types that aren't known are skipped.
	/// </remarks>
	/// <param name="content">The festive changes page.</param>
	/// <returns>The changed collections and the food and garden waste suspension.</returns>
	private static FestiveChanges ParseFestiveChanges(string content)
	{
		content = WhitespaceRegex().Replace(content, " ");

		var changedCollections = new List<ChangedCollection>();
		foreach (Match festiveChangesTable in FestiveChangesTableRegex().Matches(content))
		{
			var due = DateUtilities.ParseDateExact(festiveChangesTable.Groups["due"].Value, "d MMMM yyyy");

			foreach (Match festiveChange in FestiveChangeRegex().Matches(festiveChangesTable.Groups["table"].Value))
			{
				var binType = festiveChange.Groups["binType"].Value;

				var binName = _festiveBinTypes.FirstOrDefault(festiveBinType => binType.Contains(festiveBinType.Key, StringComparison.OrdinalIgnoreCase)).Value;
				if (binName == null)
				{
					continue;
				}

				var present = DateUtilities.ParseDateExact($"{festiveChange.Groups["present"].Value} {due.Year}", "d MMMM yyyy");
				if (present.DayNumber - due.DayNumber > 182)
				{
					present = present.AddYears(-1);
				}
				else if (due.DayNumber - present.DayNumber > 182)
				{
					present = present.AddYears(1);
				}

				changedCollections.Add(new(due, binName, present));
			}
		}

		FoodAndGardenSuspension? foodAndGardenSuspension = null;

		var suspensionMatch = FoodAndGardenSuspensionRegex().Match(content);
		if (suspensionMatch.Success)
		{
			foodAndGardenSuspension = new(
				DateUtilities.ParseDateExact(suspensionMatch.Groups["from"].Value, "d MMMM yyyy"),
				DateUtilities.ParseDateExact(suspensionMatch.Groups["until"].Value, "d MMMM yyyy")
			);
		}

		return new FestiveChanges(changedCollections, foodAndGardenSuspension);
	}

	/// <summary>
	/// Applies the festive changes carried in the metadata to the bin days.
	/// </summary>
	/// <remarks>
	/// Changes are only published on the council's website, so food and garden waste due while those collections are
	/// suspended is removed, and each bin due on a public holiday is moved to the day the council says to present it.
	/// Each service is normally collected on the same weekday, so a service listed on more than one weekday means the
	/// lookup already has the changed days, and they are left as listed.
	/// </remarks>
	/// <param name="binDays">The bin days, with the service each is for.</param>
	/// <param name="address">The address.</param>
	/// <param name="metadata">The metadata carrying the changes.</param>
	/// <returns>The bin days with the changes applied.</returns>
	private static List<(string Service, BinDay BinDay)> ApplyFestiveChanges(List<(string Service, BinDay BinDay)> binDays, Address address, Dictionary<string, string> metadata)
	{
		if (metadata.TryGetValue("foodAndGardenSuspension", out var rawSuspension) && rawSuspension.Length > 0)
		{
			var suspensionParts = rawSuspension.Split('>', 2);
			var from = DateUtilities.ParseDateExact(suspensionParts[0], "yyyy-MM-dd");
			var until = DateUtilities.ParseDateExact(suspensionParts[1], "yyyy-MM-dd");

			binDays = [.. binDays.Where(binDay => !(binDay.BinDay.Bins.Any(bin => bin.Name == "Food and Garden Waste") && binDay.BinDay.Date >= from && binDay.BinDay.Date <= until))];
		}

		var isChangedInLookup = binDays
			.GroupBy(binDay => binDay.Service)
			.Any(service => service.Select(binDay => binDay.BinDay.Date.DayOfWeek).Distinct().Count() > 1);

		if (isChangedInLookup || !metadata.TryGetValue("changedCollections", out var rawChangedCollections))
		{
			return binDays;
		}

		var changedCollections = new Dictionary<(DateOnly Due, string BinName), DateOnly>();
		foreach (var rawChangedCollection in rawChangedCollections.Split(';', StringSplitOptions.RemoveEmptyEntries))
		{
			var changedCollectionParts = rawChangedCollection.Split('>', 3);
			changedCollections[(DateUtilities.ParseDateExact(changedCollectionParts[0], "yyyy-MM-dd"), changedCollectionParts[1])] = DateUtilities.ParseDateExact(changedCollectionParts[2], "yyyy-MM-dd");
		}

		return [.. binDays.Select(binDay =>
		{
			var present = binDay.BinDay.Bins
				.Select(bin => changedCollections.TryGetValue((binDay.BinDay.Date, bin.Name), out var changed) ? changed : (DateOnly?)null)
				.FirstOrDefault(changed => changed != null);

			return present is { } date
				? (binDay.Service, new BinDay { Date = date, Address = address, Bins = binDay.BinDay.Bins })
				: binDay;
		})];
	}

	/// <summary>
	/// Creates the notice saying the dates shown include the council's festive changes.
	/// </summary>
	/// <remarks>
	/// The changes are already applied to the dates shown, so they aren't listed, as a listed change from a public
	/// holiday would read as a further change to a date that has already moved.
	/// </remarks>
	/// <param name="festiveChanges">The festive changes.</param>
	/// <returns>The notice, or null if there are no changes.</returns>
	private static Notice? CreateNotice(FestiveChanges festiveChanges)
	{
		if (festiveChanges.ChangedCollections.Count == 0 && festiveChanges.FoodAndGardenSuspension == null)
		{
			return null;
		}

		var paragraphs = new List<string>();
		var dates = new List<DateOnly>();

		if (festiveChanges.ChangedCollections.Count > 0)
		{
			paragraphs.Add("Some collection days change over Christmas and New Year.");
			paragraphs.Add("The dates shown already include these changes.");
			dates.AddRange(festiveChanges.ChangedCollections.Select(collection => collection.Present));
		}

		if (festiveChanges.FoodAndGardenSuspension is { } suspension)
		{
			paragraphs.Add(string.Create(CultureInfo.InvariantCulture, $"There are no food and garden waste collections from {suspension.From:dddd d MMMM} to {suspension.Until:dddd d MMMM}."));
			dates.Add(suspension.Until);
		}

		return NoticeUtilities.CreateNotice(
			string.Concat(paragraphs.Select(paragraph => $"<p>{paragraph}</p>")),
			new(_festiveChangesUrl),
			dates.Max()
		);
	}
}
