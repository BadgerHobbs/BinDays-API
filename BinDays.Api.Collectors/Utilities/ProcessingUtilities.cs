namespace BinDays.Api.Collectors.Utilities;

using BinDays.Api.Collectors.Models;
using System;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;

/// <summary>
/// Provides utility methods for processing data.
/// </summary>
public static partial class ProcessingUtilities
{
	/// <summary>
	/// Regex to parse set-cookies.
	/// </summary>
	[GeneratedRegex(@"(?:^|,|\r?\n)\s*(?<cookie>[^=;\s]+=[^;]+)")]
	private static partial Regex CookieRegex();

	/// <summary>
	/// Regex to match whitespace.
	/// </summary>
	[GeneratedRegex(@"\s+")]
	private static partial Regex WhitespaceRegex();

	/// <summary>
	/// Converts a dictionary of string key-value pairs into a URL-encoded form data string.
	/// </summary>
	/// <param name="dictionary">The dictionary to convert.</param>
	/// <returns>A URL-encoded form data string.</returns>
	public static string ConvertDictionaryToFormData(Dictionary<string, string> dictionary)
	{
		if (dictionary == null || dictionary.Count == 0)
		{
			return string.Empty;
		}

		var formData = string.Join("&", dictionary.Select(kvp =>
			$"{HttpUtility.UrlEncode(kvp.Key)}={HttpUtility.UrlEncode(kvp.Value)}"));

		return formData;
	}

	/// <summary>
	/// Builds a multipart/form-data request body from a dictionary of fields.
	/// </summary>
	/// <param name="boundary">The multipart boundary string (without leading --).</param>
	/// <param name="fields">The form fields to include in order.</param>
	/// <returns>A multipart/form-data body string with CRLF line endings.</returns>
	public static string BuildMultipartFormData(string boundary, Dictionary<string, string> fields)
	{
		var sb = new StringBuilder();

		foreach (var kvp in fields)
		{
			sb.Append($"--{boundary}\r\n");
			sb.Append($"Content-Disposition: form-data; name=\"{kvp.Key}\"\r\n");
			sb.Append("\r\n");
			sb.Append(kvp.Value);
			sb.Append("\r\n");
		}

		sb.Append($"--{boundary}--\r\n");

		return sb.ToString();
	}

	/// <summary>
	/// Processes a collection of BinDay objects by filtering for future dates and merging by date.
	/// </summary>
	/// <param name="binDays">The collection of BinDay objects to process.</param>
	/// <returns>A read-only collection of processed BinDay objects.</returns>
	public static IReadOnlyCollection<BinDay> ProcessBinDays(IEnumerable<BinDay> binDays)
	{
		// Filter out bin days in the past
		var futureBinDays = GetFutureBinDays(binDays);

		// Merge the bin days
		var mergedBinDays = MergeBinDays(futureBinDays);

		return mergedBinDays;
	}

	/// <summary>
	/// Moves each bin to the revised date the council has published for it, for example over Christmas, then
	/// processes the bin days as <see cref="ProcessBinDays"/> does.
	/// </summary>
	/// <remarks>
	/// Use this only for revised dates the council itself publishes, never for dates worked out from a pattern.
	/// Bins are moved one at a time, so bins collected together can move to different dates.
	/// </remarks>
	/// <param name="binDays">The bin days to reschedule.</param>
	/// <param name="getRevisedDate">Returns the date a bin is collected on, given its scheduled date.</param>
	/// <returns>The rescheduled bin days, in date order.</returns>
	public static IReadOnlyCollection<BinDay> RescheduleBinDays(IEnumerable<BinDay> binDays, Func<DateOnly, Bin, DateOnly> getRevisedDate)
	{
		var rescheduledBinDays = binDays.SelectMany(binDay => binDay.Bins.Select(bin => new BinDay
		{
			Date = getRevisedDate(binDay.Date, bin),
			Address = binDay.Address,
			Bins = [bin],
		}));

		return [.. ProcessBinDays(rescheduledBinDays).OrderBy(binDay => binDay.Date)];
	}

	/// <summary>
	/// Merges a collection of BinDay objects, combining those with the same date.
	/// </summary>
	/// <param name="binDays">The collection of BinDay objects to merge.</param>
	/// <returns>A read-only collection of merged BinDay objects.</returns>
	public static IReadOnlyCollection<BinDay> MergeBinDays(IEnumerable<BinDay> binDays)
	{
		var mergedBinDays = new List<BinDay>();

		// Group the input BinDay objects by their Date property.
		var groupedBinDays = binDays.GroupBy(bd => bd.Date);

		// Iterate through each group of BinDay objects with the same date.
		foreach (var group in groupedBinDays)
		{
			// Initialize a list to store the merged Bins for the current date.
			var mergedBins = new List<Bin>();

			// Add all Bins from the current BinDay to the mergedBins list.
			foreach (var binDay in group)
			{
				mergedBins.AddRange(binDay.Bins);
			}

			// Create a new BinDay object with the merged Bins, the common date, and the address from the first BinDay in the group.
			var mergedBinDay = new BinDay
			{
				Date = group.Key,
				Address = group.First().Address,
				Bins = [.. mergedBins.DistinctBy(b => b.Name)]
			};
			mergedBinDays.Add(mergedBinDay);
		}

		return [.. mergedBinDays];
	}

	/// <summary>
	/// Filters a collection of BinDay objects to only include those with dates in the future.
	/// </summary>
	/// <param name="binDays">The collection of BinDay objects to filter.</param>
	/// <returns>A read-only collection of BinDay objects with dates in the future.</returns>
	public static IReadOnlyCollection<BinDay> GetFutureBinDays(IEnumerable<BinDay> binDays)
	{
		var futureBinDays = new List<BinDay>();
		var today = DateOnly.FromDateTime(DateTime.Now);

		foreach (var binDay in binDays)
		{
			if (binDay.Date >= today)
			{
				futureBinDays.Add(binDay);
			}
		}

		// Sort bin days in ascending order by date
		futureBinDays.Sort((a, b) => a.Date.CompareTo(b.Date));

		return [.. futureBinDays];
	}

	/// <summary>
	/// Parses a 'Set-Cookie' header string and extracts the cookie key-value pairs
	/// suitable for use in a 'Cookie' request header.
	/// </summary>
	/// <param name="setCookieHeader">The raw 'Set-Cookie' header string containing one or more cookie definitions.</param>
	/// <returns>A string containing the cookie key-value pairs (e.g. "key1=value1; key2=value2")
	/// ready for use in a 'Cookie' request header, or an empty string if the input is null or empty.</returns>
	public static string ParseSetCookieHeaderForRequestCookie(string setCookieHeader)
	{
		if (string.IsNullOrWhiteSpace(setCookieHeader))
		{
			return string.Empty;
		}

		var matches = CookieRegex().Matches(setCookieHeader);

		var cookieValues = matches
			.Cast<Match>()
			.Select(m => m.Groups["cookie"].Value.Trim())
			.Where(cv => !string.IsNullOrWhiteSpace(cv))
			.ToList();


		return string.Join("; ", cookieValues);
	}

	/// <summary>
	/// Formats a postcode by ensuring there is a single space separating the outward and inward codes.
	/// </summary>
	/// <param name="postcode">The postcode string to format. It can be with or without spaces and in any case.</param>
	/// <returns>
	/// The formatted postcode in uppercase with a single space in the correct position (e.g. "SW1A 0AA"),
	/// or the original string if it's null or whitespace.
	/// </returns>
	public static string FormatPostcode(string postcode)
	{
		if (string.IsNullOrWhiteSpace(postcode))
		{
			return postcode;
		}

		// Remove all existing whitespace and convert to uppercase
		var formattedPostcode = WhitespaceRegex().Replace(postcode, "").ToUpper();

		// Insert a space before the last three characters
		if (formattedPostcode.Length > 3)
		{
			formattedPostcode = formattedPostcode.Insert(formattedPostcode.Length - 3, " ");
		}

		return formattedPostcode;
	}

	/// <summary>
	/// Gets a collection of bins that match a given service based on their keys.
	/// </summary>
	/// <param name="bins">The collection of all possible Bin objects.</param>
	/// <param name="service">The service string to match against the bin keys.</param>
	/// <returns>A read-only collection of Bin objects that match the given service.</returns>
	/// <remarks>
	/// A service that matches nothing is recorded with <see cref="UnmatchedServiceTracker"/>, so
	/// the lookup can report it however the collector goes on to handle it. Only pass this the
	/// council's collection services: filter out entries that are known not to be collections
	/// (holiday notices, events) beforehand, or they will be reported as unmatched.
	/// </remarks>
	public static IReadOnlyCollection<Bin> GetMatchingBins(IReadOnlyCollection<Bin> bins, string service)
	{
		IReadOnlyCollection<Bin> matchingBins = [.. bins.Where(bin =>
			bin.Keys.Any(key =>
				service.Contains(key, StringComparison.OrdinalIgnoreCase)
			)
		)];

		if (matchingBins.Count == 0)
		{
			UnmatchedServiceTracker.Record(service);
		}

		return matchingBins;
	}
}
