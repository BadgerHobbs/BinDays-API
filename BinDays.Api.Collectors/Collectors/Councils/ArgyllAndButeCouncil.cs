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
	/// Christmas 2026 and New Year 2027 collections the council has moved to the Sunday after, keyed by the scheduled date.
	/// </summary>
	private static readonly IReadOnlyDictionary<DateOnly, DateOnly> _sundayRevisedCollectionDates = new Dictionary<DateOnly, DateOnly>
	{
		{ new(2026, 12, 25), new(2026, 12, 27) },
		{ new(2027, 1, 1), new(2027, 1, 3) },
	};

	/// <summary>
	/// Christmas 2026 and New Year 2027 collections the council has moved to the Saturday after, keyed by the scheduled date.
	/// </summary>
	private static readonly IReadOnlyDictionary<DateOnly, DateOnly> _saturdayRevisedCollectionDates = new Dictionary<DateOnly, DateOnly>
	{
		{ new(2026, 12, 25), new(2026, 12, 26) },
		{ new(2027, 1, 1), new(2027, 1, 2) },
	};

	/// <summary>
	/// Revised household collection dates the council has published for Christmas 2026 and New Year 2027, by postcode
	/// district. The council's lookup still shows the scheduled dates.
	/// </summary>
	/// <remarks>
	/// The council publishes the changes by area on
	/// https://www.argyll-bute.gov.uk/rubbish-and-recycling/festive-bin-arrangements. Areas with no household changes
	/// (Bute, Mid Argyll, Mull, Coll, Colonsay and Tiree) are left out, as are districts that straddle two areas and the
	/// single Jura and Glen Road green bin round, which can't be told apart by postcode.
	/// </remarks>
	private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<DateOnly, DateOnly>> _revisedCollectionDatesByPostcodeDistrict = new Dictionary<string, IReadOnlyDictionary<DateOnly, DateOnly>>
	{
		// Helensburgh and Lomond
		{ "G82", _sundayRevisedCollectionDates },
		{ "G83", _sundayRevisedCollectionDates },
		{ "G84", _sundayRevisedCollectionDates },
		// Dunoon and Cowal
		{ "PA21", _saturdayRevisedCollectionDates },
		{ "PA22", _saturdayRevisedCollectionDates },
		{ "PA23", _saturdayRevisedCollectionDates },
		{ "PA24", _saturdayRevisedCollectionDates },
		{ "PA25", _saturdayRevisedCollectionDates },
		{ "PA26", _saturdayRevisedCollectionDates },
		{ "PA27", _saturdayRevisedCollectionDates },
		// Kintyre and Campbeltown
		{ "PA28", _saturdayRevisedCollectionDates },
		// Oban and Lorn
		{ "PA34", _saturdayRevisedCollectionDates },
		{ "PA35", _saturdayRevisedCollectionDates },
		{ "PA37", _saturdayRevisedCollectionDates },
		{ "PA38", _saturdayRevisedCollectionDates },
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

			var postcodeDistrict = address.Postcode!.Replace(" ", string.Empty).ToUpperInvariant()[..^3];
			var revisedCollectionDates = _revisedCollectionDatesByPostcodeDistrict.GetValueOrDefault(postcodeDistrict);

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.RescheduleBinDays(binDays, (date, _) => revisedCollectionDates?.GetValueOrDefault(date, date) ?? date),
			};

			return getBinDaysResponse;
		}

		throw new InvalidOperationException("Invalid client-side request.");
	}
}
