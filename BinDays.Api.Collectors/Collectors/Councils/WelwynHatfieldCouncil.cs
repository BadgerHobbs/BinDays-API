namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Welwyn Hatfield Council.
/// </summary>
internal sealed partial class WelwynHatfieldCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Welwyn Hatfield Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.welhat.gov.uk/rubbish-recycling/check-bin-collection-day");

	/// <inheritdoc/>
	public override string GovUkId => "welwyn-hatfield";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for homes with wheeled bins.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Domestic Waste" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Recycling Collection" ],
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food Waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden Waste" ],
		},
	];

	/// <summary>
	/// The list of bin types for homes with weekly refuse collections. They have no wheeled bins, so
	/// use sacks supplied by the council for refuse, and separate boxes for paper and other recycling.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _weeklyBinTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Any,
			Keys = [ "Domestic Waste" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Glass, Plastic, Metal & Cardboard Recycling",
			Colour = BinColour.Red,
			Keys = [ "Recycling Collection" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Paper Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling Collection" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Green,
			Keys = [ "Food Waste" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Brown,
			Keys = [ "Garden Waste" ],
		},
	];

	/// <summary>
	/// The URL of the council's collection day form.
	/// </summary>
	private const string _formUrl = "https://www.welhat.gov.uk/xfp/form/214";

	/// <summary>
	/// The number of the form's first page, which searches for an address.
	/// </summary>
	private const string _page = "492";

	/// <summary>
	/// The name of the form's address question.
	/// </summary>
	private const string _addressQuestion = "q9f451fe0ca70775687eeedd1e54b359e55f7c10c";

	/// <summary>
	/// Regex for the token from the form page.
	/// </summary>
	[GeneratedRegex(@"name=""__token"" value=""(?<token>[^""]+)""")]
	private static partial Regex TokenRegex();

	/// <summary>
	/// Regex for the form's hidden questions, which the council uses to work out the collection round.
	/// </summary>
	[GeneratedRegex(@"<input type=""hidden"" name=""(?<name>q[0-9a-f]{40})"" id=""[^""]*"" value=""(?<value>[^""]*)"">")]
	private static partial Regex HiddenQuestionRegex();

	/// <summary>
	/// Regex for the addresses from the property options.
	/// </summary>
	[GeneratedRegex(@"<option\s+value=""(?<uid>\d+)""[^>]*>\s*(?<address>[^<]+?)\s*</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for the collection round (e.g. "North Blue", "South Red" or "Weekly") from the results page.
	/// </summary>
	[GeneratedRegex(@"name=""q2b01fe9344c7857d0dee3c6694c8705c9ee40f3f""[^>]* value=""(?<round>[^""]+)""")]
	private static partial Regex RoundRegex();

	/// <summary>
	/// Regex for the bin days from the results table.
	/// </summary>
	[GeneratedRegex(@"<tr>\s*<td>(?<service>.*?)</td>\s*<td>(?<date>.*?)</td>\s*</tr>")]
	private static partial Regex BinDaysRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the form token
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _formUrl,
				Method = "GET",
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting addresses
		else if (clientSideResponse.RequestId == 1)
		{
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "__token", TokenRegex().Match(clientSideResponse.Content).Groups["token"].Value },
				{ "page", _page },
				{ "locale", "en_GB" },
				{ $"{_addressQuestion}_0_0", postcode },
				{ "callback", $$"""{"action":"ic","element":"{{_addressQuestion}}","data":0,"tableRow":-1}""" },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _formUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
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
		else if (clientSideResponse.RequestId == 2)
		{
			// Every search ends with this option, so without it the search didn't run
			if (!clientSideResponse.Content.Contains("I cannot find my property", StringComparison.Ordinal))
			{
				throw new InvalidOperationException("Unexpected address search page.");
			}

			var rawAddresses = AddressRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (Match rawAddress in rawAddresses)
			{
				var uid = rawAddress.Groups["uid"].Value;

				// Exclude the "I cannot find my property" option
				if (uid == "111111")
				{
					continue;
				}

				var address = new Address
				{
					Property = WebUtility.HtmlDecode(rawAddress.Groups["address"].Value),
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
		// Prepare client-side request for getting the form token
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _formUrl,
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
			var rawHiddenQuestions = HiddenQuestionRegex().Matches(clientSideResponse.Content)!;

			// Without these the council returns the right dates, but gives every home the "Weekly" round
			if (rawHiddenQuestions.Count == 0)
			{
				throw new InvalidOperationException("No hidden questions found on the form page.");
			}

			Dictionary<string, string> formData = new()
			{
				{ "__token", TokenRegex().Match(clientSideResponse.Content).Groups["token"].Value },
				{ "page", _page },
				{ "locale", "en_GB" },
				{ $"{_addressQuestion}_0_0", address.Postcode! },
				{ $"{_addressQuestion}_1_0", address.Uid! },
				{ "next", "Next" },
			};

			// Iterate through each hidden question, and add its value to the form data
			foreach (Match rawHiddenQuestion in rawHiddenQuestions)
			{
				formData.Add(
					rawHiddenQuestion.Groups["name"].Value,
					WebUtility.HtmlDecode(rawHiddenQuestion.Groups["value"].Value)
				);
			}

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = _formUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(formData),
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
			var round = RoundRegex().Match(clientSideResponse.Content).Groups["round"].Value;

			if (round == string.Empty)
			{
				throw new InvalidOperationException("Unexpected collections page.");
			}

			// An address with no collections has the results page without a table
			if (!clientSideResponse.Content.Contains("<table", StringComparison.Ordinal))
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			if (rawBinDays.Count == 0)
			{
				throw new InvalidOperationException("No collections found in the results table.");
			}

			var binTypes = round == "Weekly" ? _weeklyBinTypes : _binTypes;

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				// Parse the date (e.g. "Monday 4 January 2027")
				var date = DateUtilities.ParseDateExact(
					rawBinDay.Groups["date"].Value.Trim(),
					"dddd d MMMM yyyy"
				);

				var service = rawBinDay.Groups["service"].Value.Trim();
				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(binTypes, service);

				var binDay = new BinDay
				{
					Date = date,
					Address = address,
					Bins = matchedBinTypes,
				};

				binDays.Add(binDay);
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
