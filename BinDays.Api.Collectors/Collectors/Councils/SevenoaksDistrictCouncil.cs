namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for Sevenoaks District Council.
/// </summary>
internal sealed partial class SevenoaksDistrictCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Sevenoaks District Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://sevenoaks-dc-host01.oncreate.app/w/webpage/waste-collection-day");

	/// <inheritdoc/>
	public override string GovUkId => "sevenoaks";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// Keys are the council's container descriptions without their size (e.g. "Refuse Waste 180 litre bin"), followed
	/// for recycling bins by the collection type, as only the bins of individual homes ("AWC") have a green lid.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Refuse Waste bin" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "Refuse Waste sack" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Green,
			Keys = [ "Recycling bin AWC" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Any,
			Keys = [ "Recycling bin COMM" ],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Clear,
			Keys = [ "Recycling Clear sack" ],
			Type = BinType.Sack,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Orange,
			Keys = [ "Food caddy" ],
			Type = BinType.Caddy,
		},
		new()
		{
			Name = "Food Waste",
			Colour = BinColour.Orange,
			Keys = [ "Food bin" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Blue,
			Keys = [ "Garden Waste bin" ],
		},
	];

	/// <summary>
	/// Regex for the container description, next collection date and collection type from the services table rows.
	/// Services that have ended have no next collection date.
	/// </summary>
	[GeneratedRegex(@"data-fragment_id=""PCF0047550GBDJR1""[^>]*data-current_value=""(?<container>[^""]+)""[\s\S]*?data-fragment_id=""PCF0047562GBDJR1"" class=""page_fragment readonly""(?: data-current_value=""(?<date>[^""]*)"")? data-automation_identifier=[\s\S]*?data-fragment_id=""PCF0047724GBDJR1"" class=""page_fragment readonly""(?: data-current_value=""(?<collectionType>[^""]*)"")? data-automation_identifier=")]
	private static partial Regex ServicesRegex();

	/// <summary>
	/// Regex for the size within a container description (e.g. "180 litre ").
	/// </summary>
	[GeneratedRegex(@"\d+ litre ", RegexOptions.IgnoreCase)]
	private static partial Regex ContainerSizeRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = CreateLookupRequest("search", $$"""{"search_item":"{{postcode}}"}"""),
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var response = jsonDoc.RootElement.GetProperty("response");

			// The "text" property holds the number of addresses found
			if (response.GetProperty("text").GetInt32() == 0)
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var option in response.GetProperty("options").EnumerateArray())
			{
				var address = new Address
				{
					Property = option.GetProperty("summary_address").GetString()!.Trim(),
					Postcode = postcode,
					Uid = option.GetProperty("id").GetString()!,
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
		// Prepare client-side request to select the address
		if (clientSideResponse == null)
		{
			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = CreateLookupRequest("address_selected", $$"""{"selected":"{{address.Uid}}"}"""),
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request to load the collections page, whose address only works in the same session
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = jsonDoc.RootElement.GetProperty("response").GetProperty("url").GetString()!,
				Method = "GET",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "x-requested-with", Constants.XmlHttpRequest },
					{ "cookie", ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]) },
				},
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
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var resultsHtml = jsonDoc.RootElement.GetProperty("data").GetString()!;
			var rawServices = ServicesRegex().Matches(resultsHtml)!;

			if (rawServices.Count == 0)
			{
				// The page shows this message under each waste type the address has no collections for
				if (resultsHtml.Contains(">There are no records for this waste type<", StringComparison.Ordinal))
				{
					throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
				}

				throw new InvalidOperationException("No services found on the collections page.");
			}

			// Iterate through each service, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawService in rawServices)
			{
				var collectionDate = rawService.Groups["date"].Value;

				// Services that have ended have no next collection date
				if (string.IsNullOrEmpty(collectionDate))
				{
					continue;
				}

				var date = DateUtilities.ParseDateExact(collectionDate, "dd/MM/yyyy HH:mm");

				var container = ContainerSizeRegex().Replace(WebUtility.HtmlDecode(rawService.Groups["container"].Value), "");
				var service = $"{container} {rawService.Groups["collectionType"].Value}";

				var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, service);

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

	/// <summary>
	/// Creates the client-side request for an action of the address lookup on the council's page.
	/// </summary>
	private static ClientSideRequest CreateLookupRequest(string action, string parameters)
	{
		var clientSideRequest = new ClientSideRequest
		{
			RequestId = 1,
			Url = "https://sevenoaks-dc-host01.oncreate.app/w/webpage/waste-collection-day?widget_action=handle_event",
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
				{ "x-requested-with", Constants.XmlHttpRequest },
			},
			Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
			{
				{ "code_action", action },
				{ "code_params", parameters },
				{ "action_cell_id", "PCL0012033GBDJR1" },
				{ "action_page_id", "PAG0001509GBDJR1" },
			}),
		};

		return clientSideRequest;
	}
}
