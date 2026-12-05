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
	/// The collection date changes the council has published for Christmas 2026 and New Year 2027 in Dunoon and Cowal,
	/// Kintyre and Campbeltown, and Oban and Lorn.
	/// </summary>
	/// <remarks>
	/// From https://www.argyll-bute.gov.uk/rubbish-and-recycling/festive-bin-arrangements, which says the same for each
	/// of those areas.
	/// </remarks>
	private static readonly IReadOnlyCollection<DateChange> _saturdayDateChanges =
	[
		// "Collections due on Friday 25th December will instead be carried out on Saturday 26th December."
		new()
		{
			From = new(2026, 12, 25),
			To = new(2026, 12, 26),
		},
		// "Collections due on Friday 1st January will instead be carried out on Saturday 2nd January."
		new()
		{
			From = new(2027, 1, 1),
			To = new(2027, 1, 2),
		},
	];

	/// <summary>
	/// The collection date changes the council has published for Christmas 2026 and New Year 2027 in Helensburgh and Lomond.
	/// </summary>
	/// <remarks>
	/// From https://www.argyll-bute.gov.uk/rubbish-and-recycling/festive-bin-arrangements.
	/// </remarks>
	private static readonly IReadOnlyCollection<DateChange> _sundayDateChanges =
	[
		// "Household rubbish and recycling collections due on Friday 25th December will instead be carried out on Sunday 27th December."
		new()
		{
			From = new(2026, 12, 25),
			To = new(2026, 12, 27),
		},
		// "Household rubbish and recycling collections due on Friday 1st January will instead be carried out on Sunday 3rd January."
		new()
		{
			From = new(2027, 1, 1),
			To = new(2027, 1, 3),
		},
	];

	/// <summary>
	/// The collection date changes for each area, keyed by the area prefix of the collection route the property's
	/// calendar is named after (e.g. "LOM_19.pdf" in Helensburgh and Lomond).
	/// </summary>
	/// <remarks>
	/// Household collections in the other areas run as normal, apart from one round in Islay and Jura that is left out,
	/// as it covers only part of that area: "Household green bin collections due on Jura and the Glen Road on Friday
	/// 25th December will instead be carried out on Tuesday 22nd December".
	/// </remarks>
	private static readonly IReadOnlyDictionary<string, IReadOnlyCollection<DateChange>> _dateChangesByRouteArea = new Dictionary<string, IReadOnlyCollection<DateChange>>
	{
		{ "COW", _saturdayDateChanges }, // Dunoon and Cowal
		{ "KIN", _saturdayDateChanges }, // Kintyre and Campbeltown
		{ "LORN", _saturdayDateChanges }, // Oban and Lorn
		{ "LOM", _sundayDateChanges }, // Helensburgh and Lomond
	};

	/// <summary>
	/// The bin collection page URL.
	/// </summary>
	private const string _binCollectionUrl = "https://www.argyll-bute.gov.uk/rubbish-and-recycling/household-waste/bin-collection";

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
	/// Regex for the area prefix of the collection route the property's calendar is named after.
	/// </summary>
	[GeneratedRegex(@"binroutes/\d{4}/(?<area>[A-Z]+)_\d+\.pdf")]
	private static partial Regex RouteAreaRegex();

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
		// Prepare client-side request for getting the form
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _binCollectionUrl,
				Method = "GET",
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		else if (clientSideResponse.RequestId == 1)
		{
			// Prepare client-side request for posting the postcode
			var formBuildId = FormBuildIdRegex().Match(clientSideResponse.Content).Groups["formBuildId"].Value;
			var postcode = address.Postcode!;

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

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		else if (clientSideResponse.RequestId == 2)
		{
			// Prepare client-side request for posting the selected address
			var formBuildId = FormBuildIdRegex().Match(clientSideResponse.Content).Groups["formBuildId"].Value;
			var postcode = address.Postcode!;
			var uid = address.Uid!;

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
					{ "address", uid },
					{ "form_build_id", formBuildId },
					{ "form_id", _formId },
				}),
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		else if (clientSideResponse.RequestId == 3)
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

			// Properties with no route calendar, or in an area with no changes, keep their scheduled dates
			var routeArea = RouteAreaRegex().Match(clientSideResponse.Content).Groups["area"].Value;

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays, _dateChangesByRouteArea.GetValueOrDefault(routeArea)),
			};

			return getBinDaysResponse;
		}

		throw new InvalidOperationException("Invalid client-side request.");
	}
}
