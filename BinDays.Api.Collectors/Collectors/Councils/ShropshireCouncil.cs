namespace BinDays.Api.Collectors.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Vendors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

/// <summary>
/// Collector implementation for Shropshire Council.
/// </summary>
internal sealed class ShropshireCouncil : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public string Name => "Shropshire Council";

	/// <inheritdoc/>
	public Uri WebsiteUrl => new("https://bins.shropshire.gov.uk/");

	/// <inheritdoc/>
	public override string GovUkId => "shropshire";

	/// <inheritdoc/>
	public override int Version => 2;

	/// <summary>
	/// The council ID used by the Shropshire bins website API.
	/// </summary>
	private const string _councilId = "32";

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	private readonly IReadOnlyCollection<Bin> _binTypes = [
		new()
		{
			Name = "Mixed Recycling",
			Colour = BinColour.Purple,
			Keys = [ "recycling" ],
		},
		new()
		{
			Name = "Cardboard Recycling",
			Colour = BinColour.Blue,
			Keys = [ "recycling" ],
			Type = BinType.Bag,
		},
		new()
		{
			Name = "Garden & Food Waste",
			Colour = BinColour.Green,
			Keys = [ "garden" ],
		},
		new()
		{
			Name = "General Waste",
			Colour = BinColour.Black,
			Keys = [ "general" ],
		},
	];

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var requestBody = $$"""{"councilId":"{{_councilId}}","searchQuery":"{{postcode}}"}""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://bins.shropshire.gov.uk/api/getPropertySearch",
				Method = "POST",
				Headers = new() {
					{"user-agent", Constants.UserAgent},
					{"content-type", Constants.ApplicationJson},
					{"x-recaptcha-token", "BYPASS"},
				},
				Body = requestBody,
			};

			return new GetAddressesResponse { NextClientSideRequest = clientSideRequest };
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var data = jsonDoc.RootElement.GetProperty("data");

			var addresses = new List<Address>();
			foreach (var item in data.EnumerateArray())
			{
				addresses.Add(new Address
				{
					Property = item.GetProperty("name").GetString()!,
					Postcode = postcode,
					Uid = item.GetProperty("id").GetString()!,
				});
			}

			return new GetAddressesResponse { Addresses = [.. addresses] };
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <inheritdoc/>
	public GetBinDaysResponse GetBinDays(Address address, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting bin days
		if (clientSideResponse == null)
		{
			var requestBody = $$"""{"pointId":"{{address.Uid}}","pointType":"PointAddress","councilId":"{{_councilId}}"}""";

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = "https://bins.shropshire.gov.uk/api/getCollectionDays",
				Method = "POST",
				Headers = new() {
					{"user-agent", Constants.UserAgent},
					{"content-type", Constants.ApplicationJson},
					{"x-recaptcha-token", "BYPASS"},
				},
				Body = requestBody,
			};

			return new GetBinDaysResponse { NextClientSideRequest = clientSideRequest };
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 1)
		{
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var activeServices = jsonDoc.RootElement.GetProperty("activeServices");

			var binDays = new List<BinDay>();
			foreach (var service in activeServices.EnumerateArray())
			{
				var serviceName = service.GetProperty("serviceName").GetString()!;
				var matchedBins = ProcessingUtilities.GetMatchingBins(_binTypes, serviceName);

				foreach (var schedule in service.GetProperty("serviceSchedules").EnumerateArray())
				{
					if (!schedule.TryGetProperty("currentScheduledDate", out var dateElement))
						continue;

					var date = DateOnly.FromDateTime(
						DateTimeOffset.Parse(dateElement.GetString()!, CultureInfo.InvariantCulture).UtcDateTime);

					if (date < DateOnly.FromDateTime(DateTime.UtcNow))
						continue;

					binDays.Add(new BinDay
					{
						Date = date,
						Address = address,
						Bins = matchedBins,
					});
				}
			}

			return new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays),
			};
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}
}
