namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Argyll and Bute Council.
/// </summary>
internal sealed partial class ArgyllAndButeCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Argyll and Bute Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.argyll-bute.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "argyll-and-bute";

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
			Keys = [ "General" ],
		},
		new()
		{
			Name = "Paper, Cardboard, Plastics and Cartons Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling" ],
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Grey,
			Keys = [ "Glass" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "Food" ],
			Type = BinType.Caddy,
		},
	];

	/// <summary>
	/// The bin collection page URL.
	/// </summary>
	private const string _binCollectionUrl = "https://www.argyll-bute.gov.uk/rubbish-and-recycling/household-waste/bin-collection";

	/// <summary>
	/// The council's page of festive bin arrangements.
	/// </summary>
	private const string _festiveArrangementsUrl = "https://www.argyll-bute.gov.uk/rubbish-and-recycling/festive-bin-arrangements";

	/// <summary>
	/// The Drupal form identifier.
	/// </summary>
	private const string _formId = "abc_bins_dates_lookup_form";

	/// <summary>
	/// Regex for the form build id.
	/// </summary>
	[GeneratedRegex(@"name=""form_build_id""\s+value=""(?<formBuildId>[^""]+)""")]
	private static partial Regex FormBuildIdRegex();

	/// <summary>
	/// Regex for the addresses from the data.
	/// </summary>
	[GeneratedRegex(@"<option value=""(?<uid>[^""]*)""[^>]*>(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the bin days from the data.
	/// </summary>
	[GeneratedRegex(@"<tr class=""[^""]+"">\s*<td>(?<service>[^<]+)</td>\s*<td>(?<collectionDate>[^<]+)</td>")]
	private static partial Regex BinDayRegex();

	/// <summary>
	/// Regex for the introduction to the festive bin arrangements: the heading, its summary, and the body text before
	/// the arrangements for each area.
	/// </summary>
	[GeneratedRegex(@"<h1[^>]*>(?<heading>[^<]+)</h1>\s*<p class=""lgd-page-title-block__subheader"">(?<summary>[^<]+)</p>.*?<div class=""field field--name-body[^>]*>(?<body>.*?)</div>", RegexOptions.Singleline)]
	private static partial Regex FestiveNoticeRegex();

	/// <summary>
	/// Regex for the last date the festive bin arrangements cover, e.g. "up to 4th January 2027".
	/// </summary>
	[GeneratedRegex(@"up to (?<day>\d{1,2})(?:st|nd|rd|th)? (?<monthYear>(?:January|February|March|April|May|June|July|August|September|October|November|December) \d{4})")]
	private static partial Regex FestiveUntilRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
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
			// Prepare client-side request for posting the postcode
			var formBuildId = FormBuildIdRegex().Match(clientSideResponse.Content).Groups["formBuildId"].Value;

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _binCollectionUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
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
		else if (clientSideResponse.RequestId == 2)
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
				Url = _festiveArrangementsUrl,
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the form
		else if (clientSideResponse.RequestId == 1)
		{
			// The changes are published by area, which the lookup doesn't give, so they are shown as a notice rather
			// than applied. The page is optional, so a failed request just means no notice.
			var notice = clientSideResponse.IsSuccessStatusCode ? ParseFestiveNotice(clientSideResponse.Content) : null;

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _binCollectionUrl,
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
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
		else if (clientSideResponse.RequestId == 2)
		{
			// Prepare client-side request for posting the postcode
			var formBuildId = FormBuildIdRegex().Match(clientSideResponse.Content).Groups["formBuildId"].Value;
			var postcode = address.Postcode!;

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = _binCollectionUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "postcode", postcode },
					{ "form_build_id", formBuildId },
					{ "form_id", _formId },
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
		else if (clientSideResponse.RequestId == 3)
		{
			// Prepare client-side request for posting the selected address
			var formBuildId = FormBuildIdRegex().Match(clientSideResponse.Content).Groups["formBuildId"].Value;
			var postcode = address.Postcode!;
			var uid = address.Uid!;

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 4,
				Url = _binCollectionUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "postcode", postcode },
					{ "address", uid },
					{ "form_build_id", formBuildId },
					{ "form_id", _formId },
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
			// Process bin days from response
			var rawBinDays = BinDayRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value.Trim();
				var collectionDate = rawBinDay.Groups["collectionDate"].Value.Trim();

				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, service);

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateInferringYear(collectionDate, "dddd d MMMM"),
					Address = address,
					Bins = matchedBins,
				};

				binDays.Add(binDay);
			}

			var notice = NoticeUtilities.GetFromMetadata(clientSideResponse);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays),
				Notices = notice != null ? [notice] : null,
			};

			return getBinDaysResponse;
		}

		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// Parses the introduction to the festive bin arrangements as a notice, if the page has one.
	/// </summary>
	/// <param name="content">The festive bin arrangements page.</param>
	/// <returns>The notice, or null if the page has no introduction or it doesn't say the last date it covers.</returns>
	private static Notice? ParseFestiveNotice(string content)
	{
		var match = FestiveNoticeRegex().Match(content);
		var untilMatch = FestiveUntilRegex().Match(match.Groups["body"].Value);

		// The last date the arrangements cover says which Christmas they are for, so without it there is no notice
		if (!match.Success || !untilMatch.Success)
		{
			return null;
		}

		var until = DateUtilities.ParseDateExact($"{untilMatch.Groups["day"].Value} {untilMatch.Groups["monthYear"].Value}", "d MMMM yyyy");

		var html = $"<p>{match.Groups["heading"].Value}</p><p>{match.Groups["summary"].Value}</p>{match.Groups["body"].Value}";

		return NoticeUtilities.CreateNotice(html, new(_festiveArrangementsUrl), until);
	}
}
