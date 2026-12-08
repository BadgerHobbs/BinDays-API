namespace BinDays.Api.Collectors.Collectors.Vendors;

using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Base collector implementation for councils using the MyBins App platform.
/// </summary>
internal abstract partial class MyBinsAppCollectorBase : GovUkCollectorBase
{
	/// <inheritdoc/>
	public abstract Uri WebsiteUrl { get; }

	/// <inheritdoc/>
	protected abstract int AuthorityId { get; }

	/// <inheritdoc/>
	protected abstract IReadOnlyCollection<Bin> BinTypes { get; }

	/// <summary>
	/// The base URL for the MyBins App API.
	/// </summary>
	private const string _apiBaseUrl = "https://api.mybinsapp.co.uk";

	/// <summary>
	/// Regex for an empty paragraph, which the council's editor uses for a blank line.
	/// </summary>
	[GeneratedRegex(@"<p>\s*(<br\s*/?>)?\s*</p>", RegexOptions.IgnoreCase)]
	private static partial Regex EmptyParagraphRegex();

	/// <summary>
	/// Regex for paragraph tags, which the council's editor puts around every line.
	/// </summary>
	[GeneratedRegex(@"</?p\b[^>]*>", RegexOptions.IgnoreCase)]
	private static partial Regex ParagraphTagRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting addresses
		if (clientSideResponse == null)
		{
			var payload = new
			{
				authority_id = AuthorityId,
				query = postcode.Replace(" ", string.Empty).ToUpperInvariant()
			};

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_apiBaseUrl}/general/getAddresses",
				Method = "POST",
				Headers = new()
				{
					{ "content-type", Constants.ApplicationJson }
				},
				Body = JsonSerializer.Serialize(payload),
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
			var root = jsonDoc.RootElement;

			if (!root.GetProperty("success").GetBoolean())
			{
				throw new InvalidOperationException("API request failed");
			}

			var dataArray = root.GetProperty("dataArray");
			var addresses = new List<Address>();

			// Iterate through each address, and create a new address object
			foreach (var item in dataArray.EnumerateArray())
			{
				var address = new Address
				{
					Property = item.GetProperty("address_line").GetString()?.Trim(),
					Postcode = item.GetProperty("postcode").GetString()?.Trim(),
					Uid = item.GetProperty("address_id").GetString()?.Trim(),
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
			var today = DateOnly.FromDateTime(DateTime.Now);
			var fromDate = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
			var toDate = today.AddMonths(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

			var payload = new
			{
				addressId = address.Uid,
				authority_id = AuthorityId,
				from = fromDate,
				to = toDate
			};

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 1,
				Url = $"{_apiBaseUrl}/yourBin/getScheduler",
				Method = "POST",
				Headers = new()
				{
					{ "content-type", Constants.ApplicationJson }
				},
				Body = JsonSerializer.Serialize(payload),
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
			using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
			var root = jsonDoc.RootElement;

			if (!root.GetProperty("success").GetBoolean())
			{
				throw new InvalidOperationException("API request failed");
			}

			var dataArray = root.GetProperty("dataArray");
			var binDays = new List<BinDay>();
			var notices = new Dictionary<string, Notice>();

			// Iterate through each bin event, and create a new bin day object
			foreach (var item in dataArray.EnumerateArray())
			{
				// A custom period is a council notice repeated on every day it covers, not a collection
				if (item.TryGetProperty("type", out var type) && type.GetString() == "custom_period")
				{
					AddCustomPeriodNotice(notices, item);
					continue;
				}

				var binName = item.GetProperty("title").GetString()?.Trim();
				if (string.IsNullOrEmpty(binName))
				{
					continue;
				}

				var startString = item.GetProperty("start").GetString();
				if (string.IsNullOrEmpty(startString))
				{
					continue;
				}

				// Parse ISO 8601 datetime (e.g. "2026-01-26T16:00:00+00:00")
				var date = DateOnly.FromDateTime(DateTime.Parse(startString, CultureInfo.InvariantCulture));

				var matchedBins = ProcessingUtilities.GetMatchingBins(BinTypes, binName);

				if (matchedBins.Count > 0)
				{
					binDays.Add(new BinDay
					{
						Date = date,
						Address = address,
						Bins = matchedBins
					});
				}
			}

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays),
				Notices = notices.Count > 0 ? [.. notices.Values] : null,
			};

			return getBinDaysResponse;
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// Adds the notice for a custom period, such as festive collection changes, once per period.
	/// </summary>
	/// <remarks>
	/// The council sets each period's text and its from and to dates. A period without its text or dates is skipped
	/// rather than failing the lookup, as notices are optional.
	/// </remarks>
	/// <param name="notices">The notices found so far, by custom period id.</param>
	/// <param name="item">The custom period event.</param>
	private void AddCustomPeriodNotice(Dictionary<string, Notice> notices, JsonElement item)
	{
		var id = item.TryGetProperty("custom_period_id", out var idElement) ? idElement.GetString() : null;

		if (id == null || notices.ContainsKey(id)
			|| !item.TryGetProperty("from_date", out var fromElement)
			|| !item.TryGetProperty("to_date", out var toElement)
			|| !DateOnly.TryParseExact(fromElement.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from)
			|| !DateOnly.TryParseExact(toElement.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var until))
		{
			return;
		}

		var title = item.TryGetProperty("title", out var titleElement) ? titleElement.GetString() : null;
		var description = item.TryGetProperty("description", out var descriptionElement) ? descriptionElement.GetString() : null;

		var notice = NoticeUtilities.CreateNotice($"<p>{title}</p>{ConvertLinesToBreaks(description ?? string.Empty)}", WebsiteUrl, until, from);

		if (notice != null)
		{
			notices[id] = notice;
		}
	}

	/// <summary>
	/// Converts a custom period's description so its lines stay together.
	/// </summary>
	/// <remarks>
	/// The council's editor puts every line in its own paragraph and marks a blank line with an empty one, so each
	/// paragraph becomes a line break and each empty paragraph a blank line. Otherwise every line, such as each moved
	/// collection day, would be set apart from the next.
	/// </remarks>
	/// <param name="description">The custom period's description HTML.</param>
	/// <returns>The description HTML, with lines split by line breaks and blank lines by empty divs.</returns>
	private static string ConvertLinesToBreaks(string description)
	{
		var html = EmptyParagraphRegex().Replace(description, "<div></div>");
		return ParagraphTagRegex().Replace(html, "<br>");
	}
}
