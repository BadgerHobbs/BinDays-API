namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Bristol City Council.
/// </summary>
internal sealed partial class BristolCityCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Bristol City Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_formUrl);

	/// <inheritdoc/>
	public override string GovUkId => "bristol";

	/// <inheritdoc/>
	public BankHolidayChanges BankHolidayChanges => BankHolidayChanges.InCouncilData;

	/// <inheritdoc/>
	public int? BankHolidayChangesConfirmedFor => 2026;

	/// <summary>
	/// The URL of the council's collection day finder.
	/// </summary>
	private const string _formUrl = "https://waste.bristol.gov.uk/collection-day-finder";

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes = [
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Black wheelie bin", "General waste bin" ],
		},
		new()
		{
			Name = "Cans & Plastics Recycling",
			Colour = BinColour.Green,
			Keys = [ "Green recycling box", "Cans, foil and plastic recycling bin" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Cans & Plastics Recycling",
			Colour = BinColour.Red,
			Keys = [ "Red recycling bag" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Paper & Cardboard Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue recycling bag" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Brown Paper & Cardboard Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Blue recycling sack", "Cardboard recycling bin", "Paper recycling bin" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Black,
			Keys = [ "Black recycling box", "Mixed glass recycling bin" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Brown,
			Keys = [ "Food waste bin" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys = [ "Garden waste bin" ],
		},
	];

	/// <summary>
	/// Regex for the CSRF token in the council's forms.
	/// </summary>
	[GeneratedRegex(@"name=""_csrf"" value=""(?<csrfToken>[^""]+)""")]
	private static partial Regex CsrfTokenRegex();

	/// <summary>
	/// Regex for the addresses in the address list.
	/// </summary>
	[GeneratedRegex(@"<option value=""?UPRN(?<uid>\d+)""?[^>]*>(?<address>[^<]+)</option>")]
	private static partial Regex AddressRegex();

	/// <summary>
	/// Regex for each container's name and next collection date, paired by the ID prefix they share.
	/// </summary>
	[GeneratedRegex(@"id=""(?<id>\w+)ContainerName"">(?<name>[^<]+)<.*?id=""\k<id>NextCollectionDate"">(?<date>[^<]+)<", RegexOptions.Singleline)]
	private static partial Regex BinDaysRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the form
		if (clientSideResponse == null)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateFormRequest(),
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting addresses
		else if (clientSideResponse.RequestId == 1)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateFormSubmission("choose-an-address", clientSideResponse, new()
				{
					{ "postcode", postcode },
				}),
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
				var addressParts = WebUtility.HtmlDecode(rawAddress.Groups["address"].Value)
					.Split(' ', StringSplitOptions.RemoveEmptyEntries);

				var address = new Address
				{
					Property = string.Join(' ', addressParts),
					Postcode = postcode,
					Uid = rawAddress.Groups["uid"].Value,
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
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateFormRequest(),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting bin days
		else if (clientSideResponse.RequestId == 1)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateFormSubmission("your-collections", clientSideResponse, new()
				{
					{ "postcode", address.Postcode! },
					{ "gazId", $"UPRN{address.Uid}" },
				}),
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 2)
		{
			var rawBinDays = BinDaysRegex().Matches(clientSideResponse.Content)!;

			// Iterate through each container, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var containerName = WebUtility.HtmlDecode(rawBinDay.Groups["name"].Value).Trim();
				var collectionDate = rawBinDay.Groups["date"].Value.Trim();

				// Containers with no upcoming collection (e.g. garden waste out of season) have no date
				if (collectionDate == "Not available")
				{
					continue;
				}

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateInferringYear(collectionDate, "dddd d MMMM"),
					Address = address,
					Bins = ProcessingUtilities.GetMatchingBins(_binTypes, containerName),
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

	/// <summary>
	/// Creates the client-side request for getting the form, which starts the session.
	/// </summary>
	/// <returns>The client-side request for the form.</returns>
	private static ClientSideRequest CreateFormRequest()
	{
		return new ClientSideRequest
		{
			RequestId = 1,
			Url = _formUrl,
			Method = "GET",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
			},
		};
	}

	/// <summary>
	/// Creates the client-side request for submitting a step of the form, using the session from the form's response.
	/// </summary>
	/// <param name="step">The form step to submit.</param>
	/// <param name="clientSideResponse">The client-side response for the form.</param>
	/// <param name="formData">The form fields to submit.</param>
	/// <returns>The client-side request for the form step.</returns>
	private static ClientSideRequest CreateFormSubmission(string step, ClientSideResponse clientSideResponse, Dictionary<string, string> formData)
	{
		formData.Add("_csrf", CsrfTokenRegex().Match(clientSideResponse.Content).Groups["csrfToken"].Value);

		return new ClientSideRequest
		{
			RequestId = 2,
			Url = $"{_formUrl}/{step}",
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
				{ "cookie", ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]) },
			},
			Body = ProcessingUtilities.ConvertDictionaryToFormData(formData),
		};
	}
}
