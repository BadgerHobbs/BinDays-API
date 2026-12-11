namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Rochford District Council.
/// </summary>
internal sealed partial class RochfordDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Rochford District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.rochford.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "rochford";

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.HandledByCollector;

	/// <inheritdoc/>
	public override int Version => 2;

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Purple,
			Keys = [ "Non-recyclables" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Grey,
			Keys = [ "Recyclables" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Yellow,
			Keys = [ "Compost" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Yellow,
			Keys = [ "Compost" ],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// The bin collection page URL.
	/// </summary>
	private const string _binCollectionUrl = "https://www.rochford.gov.uk/bins-and-collections";

	/// <summary>
	/// The Drupal AJAX endpoint for bin collection form submissions.
	/// </summary>
	private const string _binCollectionAjaxUrl = "https://www.rochford.gov.uk/bins-and-collections?ajax_form=1&_wrapper_format=drupal_ajax";

	/// <summary>
	/// The Drupal form identifier.
	/// </summary>
	private const string _formId = "waste_collection_block_ajax_form";

	/// <summary>
	/// Regex for the form build id.
	/// </summary>
	[GeneratedRegex(@"name=""form_build_id""[\s\S]*?value=""(?<formBuildId>[^""]+)""")]
	private static partial Regex FormBuildIdRegex();

	/// <summary>
	/// Regex for the addresses from the data.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>[^""]*)"">(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the bin days from the data.
	/// </summary>
	[GeneratedRegex(@"<td class=""waste-collection__day--day govuk-table__cell""><time datetime=""(?<date>[^""]+)"">[^<]+</time></td>\s*<td class=""waste-collection__day--type govuk-table__cell"">(?<service>[^<]+)\s*</td>")]
	private static partial Regex BinDayRegex();

	/// <summary>
	/// Regex for the normal and revised collection days of each row in the Christmas collection changes table.
	/// </summary>
	[GeneratedRegex(@"<td class=""govuk-table__cell"">\w+ (?<normal>\d{1,2} \w+ \d{4})</td>\s*<td class=""govuk-table__cell"">\w+ (?<revised>\d{1,2} \w+ \d{4})</td>")]
	private static partial Regex RevisedCollectionDayRegex();

	/// <summary>
	/// Regex for the heading of the Christmas collection changes table, and the notes that follow the table.
	/// </summary>
	[GeneratedRegex(@"id=""christmas-collection-changes-0""[^>]*>(?<heading>[^<]+)</h2>.*?</table>(?<notes>.*?)<hr", RegexOptions.Singleline)]
	private static partial Regex ChristmasNoticeRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the postcode form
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
		// Prepare client-side request for posting the postcode
		else if (clientSideResponse.RequestId == 1)
		{
			var formBuildId = FormBuildIdRegex().Match(clientSideResponse.Content).Groups["formBuildId"].Value;

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _binCollectionAjaxUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
					{ "x-requested-with", Constants.XmlHttpRequest },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "postcode", postcode },
					{ "form_build_id", formBuildId },
					{ "form_id", _formId },
				}),
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 2)
		{
			var insertData = GetInsertData(clientSideResponse.Content);
			var rawAddresses = AddressRegex().Matches(insertData)!;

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
		// The Uid is a bare UPRN. Every call re-fetches a fresh form_build_id rather than reusing
		// one embedded in the Uid, since Drupal's form_build_id is a session token that expires
		// server-side -- a Uid saved by the app and replayed later must keep working indefinitely.
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _binCollectionUrl,
				Method = "GET",
			};

			return new GetBinDaysResponse { NextClientSideRequest = clientSideRequest };
		}
		else if (clientSideResponse.RequestId == 1)
		{
			var formBuildId = FormBuildIdRegex().Match(clientSideResponse.Content).Groups["formBuildId"].Value;

			// The bin collections page also has the Christmas collection changes table, so read it here and carry it
			// through to the bin days response
			var rawRevisedCollectionDays = RevisedCollectionDayRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each changed collection day, and pair its normal date with its revised date
			var revisedCollectionDays = new List<string>();
			foreach (Match rawRevisedCollectionDay in rawRevisedCollectionDays)
			{
				revisedCollectionDays.Add($"{rawRevisedCollectionDay.Groups["normal"].Value}>{rawRevisedCollectionDay.Groups["revised"].Value}");
			}

			var notice = ParseChristmasNotice(clientSideResponse.Content, rawRevisedCollectionDays);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _binCollectionAjaxUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
					{ "x-requested-with", Constants.XmlHttpRequest },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "postcode", address.Postcode! },
					{ "form_build_id", formBuildId },
					{ "form_id", _formId },
				}),
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "revisedCollectionDays", string.Join(';', revisedCollectionDays) },
						{ NoticeUtilities.MetadataKey, NoticeUtilities.ToMetadataValue(notice) },
					},
				},
			};

			return new GetBinDaysResponse { NextClientSideRequest = clientSideRequest };
		}
		else if (clientSideResponse.RequestId == 2)
		{
			var insertData = GetInsertData(clientSideResponse.Content);
			var formBuildId = FormBuildIdRegex().Match(insertData).Groups["formBuildId"].Value;

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = _binCollectionAjaxUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
					{ "x-requested-with", Constants.XmlHttpRequest },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "uprn", address.Uid! },
					{ "form_build_id", formBuildId },
					{ "form_id", _formId },
				}),
				Options = new ClientSideOptions
				{
					Metadata = clientSideResponse.Options.Metadata,
				},
			};

			return new GetBinDaysResponse { NextClientSideRequest = clientSideRequest };
		}
		else if (clientSideResponse.RequestId == 3)
		{
			return ParseBinDaysResponse(address, clientSideResponse);
		}

		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// Parses bin days from a Drupal AJAX response, applies the Christmas collection changes, and returns the result.
	/// </summary>
	private GetBinDaysResponse ParseBinDaysResponse(Address address, ClientSideResponse clientSideResponse)
	{
		var insertData = GetInsertData(clientSideResponse.Content);
		var rawBinDays = BinDayRegex().Matches(insertData)!;

		var binDays = new List<(string Service, BinDay BinDay)>();
		foreach (Match rawBinDay in rawBinDays)
		{
			var service = rawBinDay.Groups["service"].Value.Trim();
			var dateString = rawBinDay.Groups["date"].Value.Trim();

			// The council's service names overlap as substrings -- "Non-recyclables" contains
			// "Recyclables" -- so the shared substring matcher tags every general waste collection
			// as mixed recycling as well. Match the service name exactly instead.
			var matchedBins = _binTypes.Where(bin => bin.Keys.Any(key =>
				string.Equals(key, service, StringComparison.OrdinalIgnoreCase)
			));

			var binDay = new BinDay
			{
				Date = DateUtilities.ParseDateExact(dateString, "yyyy-MM-dd"),
				Address = address,
				Bins = [.. matchedBins],
			};

			binDays.Add((service, binDay));
		}

		// Christmas changes are only published as a table on the council's website, so each collection on a normal
		// day is moved to its revised day. Each service is normally collected on the same weekday, so a service listed
		// on more than one weekday means the lookup already has the revised days, and they are left as listed. This
		// also stops a chained change (Friday to Monday, and Monday to Tuesday) moving a collection twice.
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

		return new GetBinDaysResponse
		{
			BinDays = ProcessingUtilities.ProcessBinDays(binDays.Select(binDay => binDay.BinDay)),
			Notices = notice != null ? [notice] : null,
		};
	}

	/// <summary>
	/// Parses the notes under the Christmas collection changes table as a notice, if the page has them.
	/// </summary>
	/// <param name="content">The bin collections page.</param>
	/// <param name="rawRevisedCollectionDays">The changed rows of the table.</param>
	/// <returns>The notice, or null if the page has no notes or no changed collections.</returns>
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

		return NoticeUtilities.CreateNotice(html, new($"{_binCollectionUrl}#christmas-collection-changes"), until, from);
	}

	/// <summary>
	/// Gets the inserted HTML content from a Drupal AJAX response.
	/// </summary>
	private static string GetInsertData(string ajaxResponseContent)
	{
		var responseContent = ajaxResponseContent.Trim();

		if (responseContent.StartsWith("<textarea>", StringComparison.Ordinal) && responseContent.EndsWith("</textarea>", StringComparison.Ordinal))
		{
			responseContent = responseContent["<textarea>".Length..^"</textarea>".Length];
		}

		using var jsonDocument = JsonDocument.Parse(responseContent);

		// Iterate through each command, and return inserted HTML content
		foreach (var command in jsonDocument.RootElement.EnumerateArray())
		{
			if (command.GetProperty("command").GetString() == "insert")
			{
				return command.GetProperty("data").GetString()!;
			}
		}

		throw new InvalidOperationException("Invalid Drupal AJAX response.");
	}
}
