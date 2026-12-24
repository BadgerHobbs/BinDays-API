namespace BinDays.Api.Collectors.Collectors.Vendors;

using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Base collector implementation for councils using the "Public Dashboard" collection calendar app.
/// </summary>
internal abstract partial class PublicDashboardCollectorBase : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public abstract string Name { get; }

	/// <summary>
	/// Gets the URL of the council's Public Dashboard, which is also used for the lookups.
	/// </summary>
	public abstract Uri WebsiteUrl { get; }

	/// <summary>
	/// The list of bin types for this collector.
	/// </summary>
	/// <remarks>
	/// Each key is a subject from the collection calendar (e.g. "Rubbish"), followed by the kind of container:
	/// "Standard", "Communal" (shared by flats), or "Alternative" (a bag, sack or box, for homes without wheeled bins).
	/// The collection's description (e.g. "Empty Waste 1100L") comes after that, for councils where the bins depend on it.
	/// </remarks>
	protected abstract IReadOnlyCollection<Bin> BinTypes { get; }

	/// <summary>
	/// Regex for the premises from the drop-down list's data.
	/// </summary>
	[GeneratedRegex(@"(?s)DropDownList\(\{\s*""dataSource"": ejs\.data\.DataUtil\.parse\.isJson\((?<premises>\[.*?\])\),\s*""debounceDelay""")]
	private static partial Regex PremisesRegex();

	/// <summary>
	/// Regex for the collections from the calendar's data.
	/// </summary>
	[GeneratedRegex(@"(?s)""eventSettings"": \{\s*""dataSource"": ejs\.data\.DataUtil\.parse\.isJson\((?<collections>\[.*?\])\),\s*""minimumEventDuration""")]
	private static partial Regex CollectionsRegex();

	/// <summary>
	/// Regex for the containers used by homes without wheeled bins (e.g. "SM COLLECT SM Blue rubbish bag").
	/// </summary>
	[GeneratedRegex(@"(?i)\b(bag|sack|hessian|box)")]
	private static partial Regex AlternativeContainerRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = WebsiteUrl.ToString(),
				Method = "GET",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					// Cookie values can't contain spaces, so the postcode is encoded as the dashboard does
					{ "cookie", $"SelectedPostcode={Uri.EscapeDataString(postcode)}" },
				},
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
			// The dashboard shows no message for a postcode without premises. It only fills in the
			// searched postcode, and leaves out the drop-down list.
			if (clientSideResponse.Content.Contains($"name=\"SelectedPostcode\" value=\"{postcode}\"", StringComparison.Ordinal)
				&& !clientSideResponse.Content.Contains("DropDownList", StringComparison.Ordinal))
			{
				throw new AddressesNotFoundException(GovUkId, postcode);
			}

			var rawPremises = PremisesRegex().Match(clientSideResponse.Content).Groups["premises"].Value;
			using var jsonDoc = JsonDocument.Parse(rawPremises);

			// Iterate through each premises, and create a new address object
			var addresses = new List<Address>();
			foreach (var premises in jsonDoc.RootElement.EnumerateArray())
			{
				var address = new Address
				{
					// Names are followed by two spaces (e.g. "Flat 1 Hollymount  Ellison Street, Glossop, SK13 8BX")
					Property = premises.GetProperty("Premises").GetString()!.Replace("  ", " ").Trim(),
					Postcode = postcode,
					// The UPRN is a decimal number (e.g. "10010718591.0")
					Uid = $"{premises.GetProperty("UPRN").GetDecimal():0}",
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
		// Prepare client-side request for getting bin days
		if (clientSideResponse == null)
		{
			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = WebsiteUrl.ToString(),
				Method = "GET",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					// The calendar is empty without the postcode
					{ "cookie", $"SelectedPostcode={Uri.EscapeDataString(address.Postcode!)}; SelectedPremises={address.Uid}" },
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 1)
		{
			// The calendar is also empty when no premises is selected, which must not look like an
			// address without collections. The drop-down list's value is the selected premises (e.g. "10010718591.0").
			if (!clientSideResponse.Content.Contains($"\"value\": {address.Uid}.0,", StringComparison.Ordinal))
			{
				throw new InvalidOperationException("The premises is not selected on the dashboard.");
			}

			var rawCollections = CollectionsRegex().Match(clientSideResponse.Content).Groups["collections"].Value;
			using var jsonDoc = JsonDocument.Parse(rawCollections);

			// Iterate through each collection, and create a new bin day object
			var binDays = new List<BinDay>();
			foreach (var collection in jsonDoc.RootElement.EnumerateArray())
			{
				// The calendar can also show events and cancellation notices, which are not collections
				if (collection.GetProperty("AppointmentType").GetString()! != "Job")
				{
					continue;
				}

				var subject = collection.GetProperty("Subject").GetString()!;
				var description = collection.GetProperty("Description").GetString()!;
				var collectionDate = collection.GetProperty("StartTimeFormatted").GetString()!;

				var container = description switch
				{
					_ when AlternativeContainerRegex().IsMatch(description) => "Alternative",
					_ when description.Contains("Communal", StringComparison.OrdinalIgnoreCase) => "Communal",
					_ => "Standard",
				};

				var binDay = new BinDay
				{
					Date = DateUtilities.ParseDateExact(collectionDate, "dd/MM/yyyy"),
					Address = address,
					Bins = ProcessingUtilities.GetMatchingBins(BinTypes, $"{subject} {container}: {description}"),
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
