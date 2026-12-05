namespace BinDays.Api.Services;

using BinDays.Api.Collectors.Models;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

/// <summary>
/// Provides UK bank holidays from GOV.UK, so that bin days falling on one can be flagged.
/// </summary>
/// <remarks>
/// Councils often announce holiday changes in a banner while leaving the original dates in their data, so a
/// collection on a bank holiday is a useful (if not certain) sign that the dates shown are wrong. The list is held in
/// memory and refreshed daily in the background, so lookups never wait on GOV.UK. Until the first refresh completes,
/// or if GOV.UK is unavailable, no bank holidays are returned and nothing is flagged.
/// </remarks>
public sealed class BankHolidayService
{
	/// <summary>
	/// The GOV.UK bank holidays feed, covering every UK division.
	/// </summary>
	private static readonly Uri _bankHolidaysUrl = new("https://www.gov.uk/bank-holidays.json");

	/// <summary>
	/// How long a successfully fetched list is used before it is refreshed.
	/// </summary>
	private static readonly TimeSpan _refreshInterval = TimeSpan.FromDays(1);

	/// <summary>
	/// How long to wait before retrying after a failed refresh.
	/// </summary>
	private static readonly TimeSpan _retryInterval = TimeSpan.FromHours(1);

	/// <summary>
	/// Postcode areas in Scotland. TD also covers a few English addresses around Berwick-upon-Tweed (TD12, TD15).
	/// </summary>
	private static readonly HashSet<string> _scottishPostcodeAreas =
	[
		"AB", "DD", "DG", "EH", "FK", "G", "HS", "IV", "KA", "KW", "KY", "ML", "PA", "PH", "TD", "ZE",
	];

	/// <summary>
	/// Factory for the HTTP client used to fetch the feed.
	/// </summary>
	private readonly IHttpClientFactory _httpClientFactory;

	/// <summary>
	/// Logger for the service.
	/// </summary>
	private readonly ILogger<BankHolidayService> _logger;

	/// <summary>
	/// Bank holidays by division, then by date. Replaced as a whole on each refresh.
	/// </summary>
	private volatile IReadOnlyDictionary<string, IReadOnlyDictionary<DateOnly, string>> _bankHolidays =
		new Dictionary<string, IReadOnlyDictionary<DateOnly, string>>();

	/// <summary>
	/// When the next refresh is due, as UTC ticks.
	/// </summary>
	private long _nextRefreshTicks = DateTimeOffset.MinValue.UtcTicks;

	/// <summary>
	/// Set while a refresh is running, so only one runs at a time.
	/// </summary>
	private int _refreshing;

	/// <summary>
	/// Initializes a new instance of the <see cref="BankHolidayService"/> class.
	/// </summary>
	/// <param name="httpClientFactory">Factory for the HTTP client used to fetch the feed.</param>
	/// <param name="logger">Logger for the service.</param>
	public BankHolidayService(IHttpClientFactory httpClientFactory, ILogger<BankHolidayService> logger)
	{
		_httpClientFactory = httpClientFactory;
		_logger = logger;
	}

	/// <summary>
	/// Gets the bank holiday division for a postcode.
	/// </summary>
	/// <param name="postcode">The postcode.</param>
	/// <returns>The GOV.UK division name: "scotland", "northern-ireland" or "england-and-wales".</returns>
	public static string GetDivision(string postcode)
	{
		var area = new string([.. postcode.Trim().ToUpperInvariant().TakeWhile(char.IsLetter)]);

		if (area == "BT")
		{
			return "northern-ireland";
		}

		if (_scottishPostcodeAreas.Contains(area))
		{
			return "scotland";
		}

		return "england-and-wales";
	}

	/// <summary>
	/// Gets the holiday a date falls on for a postcode, when councils rarely collect and a collection shown on it has
	/// likely been moved.
	/// </summary>
	/// <remarks>
	/// These are the days themselves rather than any substitute bank holiday, as most councils collect as normal on a
	/// substitute day.
	/// </remarks>
	/// <param name="date">The date.</param>
	/// <param name="postcode">The postcode.</param>
	/// <returns>The name of the holiday, or null if none.</returns>
	public static string? GetHoliday(DateOnly date, string postcode)
	{
		return (date.Month, date.Day) switch
		{
			(12, 25) => "Christmas Day",
			(12, 26) => "Boxing Day",
			(1, 1) => "New Year's Day",
			(1, 2) when GetDivision(postcode) == "scotland" => "2nd January",
			_ => null,
		};
	}

	/// <summary>
	/// Parses the GOV.UK bank holidays feed.
	/// </summary>
	/// <param name="json">The feed content.</param>
	/// <returns>Bank holiday titles by division, then by date.</returns>
	internal static IReadOnlyDictionary<string, IReadOnlyDictionary<DateOnly, string>> ParseBankHolidays(string json)
	{
		using var jsonDoc = JsonDocument.Parse(json);

		var bankHolidays = new Dictionary<string, IReadOnlyDictionary<DateOnly, string>>();
		foreach (var division in jsonDoc.RootElement.EnumerateObject())
		{
			var events = new Dictionary<DateOnly, string>();
			foreach (var bankHoliday in division.Value.GetProperty("events").EnumerateArray())
			{
				var date = DateOnly.Parse(bankHoliday.GetProperty("date").GetString()!);
				events[date] = bankHoliday.GetProperty("title").GetString()!;
			}

			bankHolidays[division.Name] = events;
		}

		return bankHolidays;
	}

	/// <summary>
	/// Finds the bin days that fall on a bank holiday.
	/// </summary>
	/// <param name="binDays">The bin days to check.</param>
	/// <param name="bankHolidays">Bank holiday titles by date, for one division.</param>
	/// <returns>Each conflicting bin day, with the title of its bank holiday, in date order.</returns>
	internal static IReadOnlyList<(BinDay BinDay, string BankHoliday)> FindConflicts(IEnumerable<BinDay> binDays, IReadOnlyDictionary<DateOnly, string> bankHolidays)
	{
		return [.. binDays
			.Where(binDay => bankHolidays.ContainsKey(binDay.Date))
			.OrderBy(binDay => binDay.Date)
			.Select(binDay => (binDay, bankHolidays[binDay.Date]))];
	}

	/// <summary>
	/// Finds the bin days that fall on a bank holiday in the postcode's division.
	/// </summary>
	/// <param name="binDays">The bin days to check.</param>
	/// <param name="postcode">The postcode the bin days are for.</param>
	/// <returns>Each conflicting bin day, with the title of its bank holiday, in date order.</returns>
	public IReadOnlyList<(BinDay BinDay, string BankHoliday)> FindConflicts(IEnumerable<BinDay> binDays, string postcode)
	{
		RefreshIfDue();

		if (!_bankHolidays.TryGetValue(GetDivision(postcode), out var bankHolidays))
		{
			return [];
		}

		return FindConflicts(binDays, bankHolidays);
	}

	/// <summary>
	/// Starts a background refresh of the feed if one is due and none is running.
	/// </summary>
	private void RefreshIfDue()
	{
		if (DateTimeOffset.UtcNow.UtcTicks < Interlocked.Read(ref _nextRefreshTicks))
		{
			return;
		}

		if (Interlocked.CompareExchange(ref _refreshing, 1, 0) != 0)
		{
			return;
		}

		_ = Task.Run(RefreshAsync);
	}

	/// <summary>
	/// Fetches and parses the feed, keeping the previous list if that fails.
	/// </summary>
	private async Task RefreshAsync()
	{
		try
		{
			using var httpClient = _httpClientFactory.CreateClient();
			httpClient.Timeout = TimeSpan.FromSeconds(30);

			var json = await httpClient.GetStringAsync(_bankHolidaysUrl);
			_bankHolidays = ParseBankHolidays(json);

			Interlocked.Exchange(ref _nextRefreshTicks, DateTimeOffset.UtcNow.Add(_refreshInterval).UtcTicks);
			_logger.LogInformation("Refreshed UK bank holidays from GOV.UK for {DivisionCount} divisions.", _bankHolidays.Count);
		}
		// Bank holidays only enrich logging, so a GOV.UK outage must never fail a lookup.
		catch (Exception ex)
		{
			Interlocked.Exchange(ref _nextRefreshTicks, DateTimeOffset.UtcNow.Add(_retryInterval).UtcTicks);
			_logger.LogWarning(ex, "Failed to refresh UK bank holidays from GOV.UK. Retrying in {RetryInterval}.", _retryInterval);
		}
		finally
		{
			Interlocked.Exchange(ref _refreshing, 0);
		}
	}
}
