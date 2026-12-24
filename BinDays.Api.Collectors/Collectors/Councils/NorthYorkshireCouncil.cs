namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Collector implementation for North Yorkshire Council.
/// </summary>
internal sealed partial class NorthYorkshireCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "North Yorkshire Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new(_lookupUrl);

	/// <inheritdoc/>
	public override string GovUkId => "north-yorkshire";

	/// <inheritdoc/>
	public DateOnly? PreviewUntil => new(2027, 3, 31);

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// The containers and colours differ between the areas of the former district councils, so each key is the area the
	/// council gives for the address, followed by the name of the collection. Bins are being replaced to use the same
	/// colours everywhere, and where the council lists both the old and the new colour, the bin is named after both and
	/// has the same swatch as <see cref="BinColour.Any"/>. "Recycling" covers two containers in the Hambleton and
	/// Harrogate areas. The other areas have a single recycling bin, or separate collections for each of two bins, which
	/// small parts of the Hambleton and Harrogate areas also have and the rest of the county is moving to.
	/// </remarks>
	private readonly IReadOnlyCollection<Bin> _binTypes =
	[
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys =
			[
				"Hambleton: Household waste",
				"Harrogate: Household waste",
				"Richmondshire: Household waste",
				"Ryedale: Household waste",
				"Selby: Household waste",
			],
		},
		new()
		{
			Name = "General Waste",
			Colour = new("Green/Black", "#9E9E9E"),
			Keys =
			[
				"Craven: Household waste",
				"Scarborough: Household waste",
			],
		},
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Blue,
			Keys =
			[
				"Craven: Recycling",
				"Scarborough: Recycling",
			],
		},
		new()
		{
			Name = "Paper, Card, Cans & Plastics Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Hambleton: Recycling" ],
		},
		new()
		{
			Name = "Glass Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Hambleton: Recycling" ],
			Type = BinType.Box,
		},
		new()
		{
			Name = "Glass, Cans & Plastics Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Harrogate: Recycling" ],
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys = [ "Harrogate: Recycling" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = BinColour.Blue,
			Keys =
			[
				"Craven: Paper, card and cardboard",
				"Hambleton: Paper, card and cardboard",
				"Harrogate: Paper, card and cardboard",
				"Richmondshire: Paper, card and cardboard",
				"Ryedale: Paper, card and cardboard",
				"Scarborough: Paper, card and cardboard",
			],
		},
		new()
		{
			Name = "Paper & Card Recycling",
			Colour = new("Brown/Blue", "#9E9E9E"),
			Keys = [ "Selby: Paper, card and cardboard" ],
		},
		new()
		{
			Name = "Glass, Cans & Plastics Recycling",
			Colour = BinColour.Red,
			Keys =
			[
				"Craven: Glass, cans, plastic and cartons",
				"Hambleton: Glass, cans, plastic and cartons",
				"Harrogate: Glass, cans, plastic and cartons",
				"Richmondshire: Glass, cans, plastic and cartons",
				"Ryedale: Glass, cans, plastic and cartons",
				"Scarborough: Glass, cans, plastic and cartons",
			],
		},
		new()
		{
			Name = "Glass, Cans & Plastics Recycling",
			Colour = new("Blue/Red", "#9E9E9E"),
			Keys = [ "Selby: Glass, cans, plastic and cartons" ],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = BinColour.Green,
			Keys =
			[
				"Hambleton: Garden waste",
				"Richmondshire: Garden waste",
				"Selby: Garden waste",
			],
		},
		new()
		{
			Name = "Garden Waste",
			Colour = new("Brown/Green", "#9E9E9E"),
			Keys =
			[
				"Craven: Garden waste",
				"Harrogate: Garden waste",
				"Ryedale: Garden waste",
				"Scarborough: Garden waste",
			],
		},
	];

	/// <summary>
	/// The URL of the council's bin collection day lookup form.
	/// </summary>
	private const string _lookupUrl = "https://www.northyorks.gov.uk/bin-calendar/lookup";

	/// <summary>
	/// The ID of the council's bin collection day lookup form.
	/// </summary>
	private const string _formId = "bin_calendar_lookup_form";

	/// <summary>
	/// Regex for the former district council area from the address of the results page.
	/// </summary>
	[GeneratedRegex(@"/bin-calendar/(?<area>[^/]+)/results/")]
	private static partial Regex AreaRegex();

	/// <summary>
	/// Regex for the bin days from the data.
	/// </summary>
	[GeneratedRegex(@"<td>\s*(?<date>\d{1,2} \w+ \d{4})\s*</td>\s*<td>[^<]*</td>\s*<td>(?<services>.*?)</td>", RegexOptions.Singleline)]
	private static partial Regex BinDaysRegex();

	/// <summary>
	/// Regex for the services from a bin day.
	/// </summary>
	[GeneratedRegex(@"</i>\s*(?<service>[^<]+?)\s*<")]
	private static partial Regex ServiceRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_lookupUrl}?ajax_form=1",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "form_id", _formId },
					{ "postcode", postcode },
					{ "_triggering_element_name", "op" },
					{ "_triggering_element_value", "Find address" },
				}),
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
			using var jsonDoc = ParseCommands(clientSideResponse.Content);

			// The council inserts a message in place of the results when the postcode has no addresses
			if (GetInsertedHtml(jsonDoc).Contains("There was a problem finding your address from the postcode you gave us."))
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			var rawAddresses = jsonDoc.RootElement.EnumerateArray()
				.Single(command => command.TryGetProperty("method", out var method) && method.GetString() == "showResults")
				.GetProperty("args")[0];

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var rawAddress in rawAddresses.EnumerateObject())
			{
				// Exclude the placeholder option
				if (rawAddress.Name == "0")
				{
					continue;
				}

				var address = new Address
				{
					Property = rawAddress.Value.GetString()!.Trim(),
					Postcode = postcode,
					Uid = rawAddress.Name,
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
		// Prepare client-side request for getting the area of the address
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = _lookupUrl,
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
				},
				Body = ProcessingUtilities.ConvertDictionaryToFormData(new()
				{
					{ "form_id", _formId },
					{ "selected_address", address.Uid! },
					{ "submit", "Continue" },
				}),
				Options = new ClientSideOptions
				{
					FollowRedirects = false,
				},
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
			// The council redirects to the results page for the area (e.g. "/bin-calendar/Craven/results/123")
			var resultsUrl = clientSideResponse.Headers["location"];

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{resultsUrl}/ajax",
				Method = "GET",
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "area", AreaRegex().Match(resultsUrl).Groups["area"].Value },
					},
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
			using var jsonDoc = ParseCommands(clientSideResponse.Content);
			var html = GetInsertedHtml(jsonDoc);

			// Addresses the council does not collect from, or has as outside the county, show a message in place of the calendar
			if (
				html.Contains("There was a problem matching your address to the waste collection dates.")
				|| html.Contains("The postcode you entered is for an address outside the county of North Yorkshire.")
			)
			{
				throw new BinDaysNotFoundException(GovUkId, address.Postcode!, address.Uid!);
			}

			var area = clientSideResponse.Options.Metadata["area"];
			var rawBinDays = BinDaysRegex().Matches(html)!;

			// Check for unexpected pages, as otherwise they would be reported as no bin days
			if (rawBinDays.Count == 0)
			{
				throw new InvalidOperationException("No collections found on the calendar page.");
			}

			// Iterate through each bin day, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (Match rawBinDay in rawBinDays)
			{
				var date = DateUtilities.ParseDateExact(rawBinDay.Groups["date"].Value, "d MMMM yyyy");

				// Iterate through each service, and create a new bin day object
				foreach (Match rawService in ServiceRegex().Matches(rawBinDay.Groups["services"].Value)!)
				{
					var service = $"{area}: {rawService.Groups["service"].Value}";

					var matchedBinTypes = ProcessingUtilities.GetMatchingBins(_binTypes, service);

					var binDay = new BinDay
					{
						Date = date,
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

	/// <summary>
	/// Parses the page update commands from a response, which the council wraps in a textarea element.
	/// </summary>
	private static JsonDocument ParseCommands(string content)
	{
		return JsonDocument.Parse(content[content.IndexOf('[')..(content.LastIndexOf(']') + 1)]);
	}

	/// <summary>
	/// Gets the HTML which the page update commands insert into the page.
	/// </summary>
	private static string GetInsertedHtml(JsonDocument commands)
	{
		return commands.RootElement.EnumerateArray()
			.First(command => command.GetProperty("command").GetString() == "insert")
			.GetProperty("data")
			.GetString()!;
	}
}
