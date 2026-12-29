namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Rushcliffe Borough Council.
/// </summary>
internal sealed partial class RushcliffeBoroughCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Rushcliffe Borough Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://www.rushcliffe.gov.uk/recycling-and-waste/waste-collection/find-my-bin-day/");

	/// <inheritdoc/>
	public override string GovUkId => "rushcliffe";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Grey,
			Keys = [ "grey" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys = [ "blue" ],
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Purple,
			Keys = [ "glass" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "garden waste" ],
		},
	];

	/// <summary>
	/// Regex for the hidden fields of the form.
	/// </summary>
	[GeneratedRegex(@"<input[^>]*?\sname=""(?<name>__RequestVerificationToken|FormGuid|ObjectTemplateID|CurrentSectionID)""[^>]*?\svalue=""(?<value>[^""]*)""")]
	private static partial Regex HiddenFieldRegex();

	/// <summary>
	/// Regex for the normal collection day, which is blank when the address has no collections.
	/// </summary>
	[GeneratedRegex(@"Your normal collection day is:\s*<b>(?<day>[^<]*)</b>")]
	private static partial Regex CollectionDayRegex();

	/// <summary>
	/// Regex for each bin and its next collection dates (e.g. "Your next &lt;b&gt;grey&lt;/b&gt; bin collections will be ...").
	/// </summary>
	[GeneratedRegex(@"Your next\s+<b>(?<service>[^<]+)</b>(?<dates>.*?)<br")]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// Regex for the dates within a bin's collections.
	/// </summary>
	[GeneratedRegex(@"<b>(?<date>[^<]*)</b>")]
	private static partial Regex DateRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var requestBody = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "query", postcode },
				{ "searchNlpg", "True" },
			});

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://selfservice.rushcliffe.gov.uk/core/addresslookup",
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
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var addressElement in jsonDoc.RootElement.EnumerateArray())
			{
				var address = new Address
				{
					Property = addressElement.GetProperty("Value").GetString()!.Trim(),
					Postcode = postcode,
					// Uid format: "U" followed by the UPRN
					Uid = addressElement.GetProperty("Key").GetString()!,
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
		// Prepare client-side request for getting the form
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://selfservice.rushcliffe.gov.uk/renderform?t=1242&k=86BDCD8DE8D868B9E23D10842A7A4FE0F1023CCA",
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
			var requestCookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]);

			Dictionary<string, string> formData = new()
			{
				{ "Trigger", "submit" },
				{ "FF3518", address.Uid! },
			};

			// Iterate through each hidden field, and add it to the form
			foreach (Match hiddenField in HiddenFieldRegex().Matches(clientSideResponse.Content)!)
			{
				formData.Add(hiddenField.Groups["name"].Value, hiddenField.Groups["value"].Value);
			}

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = "https://selfservice.rushcliffe.gov.uk/renderform/Form",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
					{ "x-requested-with", Constants.XmlHttpRequest },
					{ "cookie", requestCookies },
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
			var collectionDay = CollectionDayRegex().Match(clientSideResponse.Content);
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// An address with no collections has a blank collection day, and no bins listed
			if (collectionDay.Success && string.IsNullOrWhiteSpace(collectionDay.Groups["day"].Value) && rawBinDays.Count == 0)
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			if (!collectionDay.Success || rawBinDays.Count == 0)
			{
				throw new InvalidOperationException("Unexpected collections page.");
			}

			// Iterate through each bin, and create a new bin day object for each of its dates
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var service = rawBinDay.Groups["service"].Value.Trim();
				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, service);
				var rawDates = DateRegex().Matches(rawBinDay.Groups["dates"].Value)!;

				if (rawDates.Count == 0)
				{
					throw new InvalidOperationException($"No collection dates found for {service}.");
				}

				foreach (Match rawDate in rawDates)
				{
					var binDay = new BinDay
					{
						Date = DateUtilities.ParseDateExact(rawDate.Groups["date"].Value.Trim(), "dd/MM/yyyy"),
						Address = address,
						Bins = matchedBinTypes,
					};

					binDays.Add(binDay);
				}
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
