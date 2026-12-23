namespace BinDays.Api.Controllers;

using BinDays.Api.Collectors.Collectors;
using BinDays.Api.Collectors.Exceptions;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Services;
using BinDays.Api.Collectors.Utilities;
using BinDays.Api.Extensions;
using BinDays.Api.Services;
using BinDays.Api.Telemetry;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// API controller for managing collectors.
/// </summary>
[ApiController]
public class CollectorsController : ControllerBase
{
	/// <summary>
	/// Service for returning specific or all collectors.
	/// </summary>
	private readonly CollectorService _collectorService;

	/// <summary>
	/// Logger for the controller.
	/// </summary>
	private readonly ILogger<CollectorsController> _logger;

	/// <summary>
	/// Distributed cache for storing responses.
	/// </summary>
	private readonly IDistributedCache _cache;

	/// <summary>
	/// Metric instruments for the controller.
	/// </summary>
	private readonly BinDaysMetrics _metrics;

	/// <summary>
	/// UK bank holidays, used to flag bin days that fall on one.
	/// </summary>
	private readonly BankHolidayService _bankHolidayService;

	/// <summary>
	/// The UK time zone, used to tell whether a bin days lookup happened overnight.
	/// </summary>
	private static readonly TimeZoneInfo _ukTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");

	/// <summary>
	/// The UK hour by which council sites are expected to have rolled forward after the previous day's collections.
	/// </summary>
	private const int _overnightRefreshHour = 8;

	/// <summary>
	/// Initializes a new instance of the <see cref="CollectorsController"/> class.
	/// </summary>
	/// <param name="collectorService">Service for retrieving collector information.</param>
	/// <param name="logger">Logger for the controller.</param>
	/// <param name="cache">Distributed cache for storing responses.</param>
	/// <param name="metrics">Metric instruments for the controller.</param>
	/// <param name="bankHolidayService">UK bank holidays, used to flag bin days that fall on one.</param>
	public CollectorsController(CollectorService collectorService, ILogger<CollectorsController> logger, IDistributedCache cache, BinDaysMetrics metrics, BankHolidayService bankHolidayService)
	{
		_collectorService = collectorService;
		_logger = logger;
		_cache = cache;
		_metrics = metrics;
		_bankHolidayService = bankHolidayService;
	}

	/// <summary>
	/// Formats a postcode string for use in a cache key by converting it to uppercase and removing spaces.
	/// </summary>
	/// <param name="postcode">The postcode string to format.</param>
	/// <returns>The formatted postcode string for cache key usage.</returns>
	private static string FormatPostcodeForCacheKey(string postcode)
	{
		return postcode.ToUpperInvariant().Replace(" ", string.Empty);
	}

	/// <summary>
	/// Reduces a gov.uk identifier to a bounded set of metric label values.
	/// The identifier arrives as an unvalidated route parameter, so an unrecognised
	/// value would otherwise mint a new time series on every request.
	/// </summary>
	/// <param name="govUkId">The gov.uk identifier.</param>
	/// <returns>The identifier if a collector is registered for it, otherwise "unknown".</returns>
	private string SafeGovUkId(string? govUkId)
	{
		if (govUkId != null && _collectorService.IsRegistered(govUkId))
		{
			return govUkId;
		}

		return BinDaysMetrics.UnknownGovUkId;
	}

	/// <summary>
	/// Attempts to retrieve and deserialize an object from the cache.
	/// Handles deserialization errors by evicting the bad cache entry.
	/// </summary>
	/// <typeparam name="T">The type to deserialize into.</typeparam>
	/// <param name="cacheKey">The cache key.</param>
	/// <param name="endpoint">The endpoint performing the read, for metric labelling.</param>
	/// <returns>The deserialized object or null if not found or invalid.</returns>
	private T? TryGetFromCache<T>(string cacheKey, string endpoint) where T : class
	{
		if (_cache.GetString(cacheKey) is string cachedResult)
		{
			try
			{
				var cached = JsonConvert.DeserializeObject<T>(cachedResult);
				_metrics.RecordCache(endpoint, CacheResults.Hit);
				return cached;
			}
			catch (Exception ex)
			{
				_logger.LogWarning(ex, "Failed to deserialize cached data for key '{CacheKey}'. Evicting invalid cache entry.", cacheKey);
				_metrics.RecordCache(endpoint, CacheResults.Corrupt);
				_cache.Remove(cacheKey);
				return null;
			}
		}

		_metrics.RecordCache(endpoint, CacheResults.Miss);
		return null;
	}

	/// <summary>
	/// Logs a warning if any bin days fall on a bank holiday in the postcode's part of the UK.
	/// </summary>
	/// <remarks>
	/// Councils often announce holiday changes in a banner while leaving the original dates in their data, so this
	/// flags dates that may be wrong. Some councils do collect on bank holidays, so a warning is a prompt to check,
	/// not proof of a bug.
	/// </remarks>
	/// <param name="binDays">The bin days returned for the address.</param>
	/// <param name="govUkId">The gov.uk identifier for the council.</param>
	/// <param name="postcode">The postcode of the address.</param>
	/// <param name="uid">The unique identifier of the address.</param>
	private void LogBankHolidayConflicts(IReadOnlyCollection<BinDay> binDays, string govUkId, string postcode, string uid)
	{
		var conflicts = _bankHolidayService.FindConflicts(binDays, postcode);

		if (conflicts.Count == 0)
		{
			return;
		}

		var formattedConflicts = string.Join("; ", conflicts.Select(conflict =>
			$"{conflict.BinDay.Date:yyyy-MM-dd} {conflict.BankHoliday} ({string.Join(", ", conflict.BinDay.Bins.Select(bin => bin.Name))})"));

		_logger.LogWarning(
			"{ConflictCount} bin day(s) for gov.uk ID: {GovUkId}, postcode: {Postcode}, UID: {Uid} fall on {Division} bank holidays: {Conflicts}.",
			conflicts.Count,
			govUkId,
			postcode,
			uid,
			BankHolidayService.GetDivision(postcode),
			formattedConflicts);
	}

	/// <summary>
	/// Calculates when a bin days response should expire from the cache.
	/// </summary>
	/// <remarks>
	/// Responses are cached until the day after the earliest bin day. A response fetched overnight is also refreshed
	/// at <see cref="_overnightRefreshHour"/> UK time. A council site that has not yet rolled forward still lists the
	/// previous day's collections, which are then filtered out as past, so without the refresh those bins would be
	/// missing from the cached response until the next remaining collection.
	/// </remarks>
	/// <param name="binDays">The bin days in the response.</param>
	/// <param name="utcNow">The current time.</param>
	/// <returns>The absolute expiration for the cache entry.</returns>
	internal static DateTimeOffset GetBinDaysCacheExpiration(IReadOnlyCollection<BinDay> binDays, DateTimeOffset utcNow)
	{
		var earliestBinDayDate = binDays.Min(binDay => binDay.Date).ToDateTime(TimeOnly.MinValue);
		var cacheExpiration = new DateTimeOffset(earliestBinDayDate.AddDays(1), TimeSpan.Zero);

		var ukNow = TimeZoneInfo.ConvertTime(utcNow, _ukTimeZone);
		if (ukNow.Hour < _overnightRefreshHour)
		{
			var overnightRefresh = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(ukNow.Date.AddHours(_overnightRefreshHour), _ukTimeZone));

			if (overnightRefresh < cacheExpiration)
			{
				cacheExpiration = overnightRefresh;
			}
		}

		return cacheExpiration;
	}

	/// <summary>
	/// Removes the notices whose last date has passed in the UK.
	/// </summary>
	/// <remarks>
	/// Applied to cached and fresh responses alike, so a notice stops being shown the day after its last date without
	/// waiting for the cache entry to expire. The cache keeps the response as the collector returned it.
	/// </remarks>
	/// <param name="response">The bin days response.</param>
	/// <param name="utcNow">The current time.</param>
	/// <returns>The response without expired notices, with <see cref="GetBinDaysResponse.Notices"/> null if none remain.</returns>
	internal static GetBinDaysResponse RemoveExpiredNotices(GetBinDaysResponse response, DateTimeOffset utcNow)
	{
		if (response.Notices == null)
		{
			return response;
		}

		var ukToday = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, _ukTimeZone).Date);
		var currentNotices = response.Notices.Where(notice => notice.Until >= ukToday).ToList();

		return new GetBinDaysResponse
		{
			NextClientSideRequest = response.NextClientSideRequest,
			BinDays = response.BinDays,
			Notices = currentNotices.Count > 0 ? [.. currentNotices] : null,
		};
	}

	/// <summary>
	/// Adds what the collector currently says about itself to a bin days response: its notices and its preview date.
	/// </summary>
	/// <remarks>
	/// Applied to cached and fresh responses alike and never cached itself, so a change to the collector reaches users
	/// on their next refresh.
	/// </remarks>
	/// <param name="response">The bin days response, as the collector returned it.</param>
	/// <param name="collector">The council's collector.</param>
	/// <param name="utcNow">The current time.</param>
	/// <returns>The response to return to the app.</returns>
	internal static GetBinDaysResponse AddCollectorDetails(GetBinDaysResponse response, ICollector collector, DateTimeOffset utcNow)
	{
		if (response.NextClientSideRequest != null)
		{
			return response;
		}

		var responseWithNotices = FestiveNotice.Add(RemoveExpiredNotices(response, utcNow), collector, utcNow);

		return new GetBinDaysResponse
		{
			BinDays = responseWithNotices.BinDays,
			Notices = responseWithNotices.Notices,
			PreviewUntil = collector.PreviewUntil,
		};
	}

	/// <summary>
	/// Gets all the collectors.
	/// </summary>
	/// <returns>An enumerable collection of collectors or an error response.</returns>
	[HttpGet]
	[Route("/collectors")]
	public IActionResult GetCollectors()
	{
		try
		{
			var result = _collectorService.GetCollectors();
			return Ok(result);
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "An unexpected error occurred while retrieving all collectors.");
			return StatusCode(StatusCodes.Status500InternalServerError, "An unexpected error occurred while fetching collectors. Please try again later.");
		}
	}

	/// <summary>
	/// Gets the collector for a given postcode, potentially requiring multiple steps via client-side responses.
	/// </summary>
	/// <param name="postcode">The postcode to search for.</param>
	/// <param name="clientSideResponse">The response from a previous client-side request, if applicable.</param>
	/// <returns>The response containing either the next client-side request to make or the collector, or an error response.</returns>
	[HttpPost]
	[Route("/collector")]
	public IActionResult GetCollector(string postcode, [FromBody] ClientSideResponse? clientSideResponse)
	{
		postcode = ProcessingUtilities.FormatPostcode(postcode);

		_metrics.RecordStep(Endpoints.Collector, clientSideResponse != null);

		var cacheKey = $"collector-{FormatPostcodeForCacheKey(postcode)}";
		var cachedResponse = TryGetFromCache<GetCollectorResponse>(cacheKey, Endpoints.Collector);

		if (cachedResponse != null)
		{
			_logger.LogInformation("Returning cached collector {CollectorName} for postcode: {Postcode}.", cachedResponse.Collector!.Name, postcode);
			_metrics.RecordLookup(Endpoints.Collector, SafeGovUkId(cachedResponse.Collector!.GovUkId), Outcomes.CacheHit);
			return Ok(cachedResponse);
		}

		try
		{
			var result = _collectorService.GetCollector(postcode, clientSideResponse);

			// Cache result if successful and no next client-side request
			if (result.NextClientSideRequest == null)
			{
				_logger.LogInformation("Successfully retrieved collector {CollectorName} for postcode: {Postcode}.", result.Collector!.Name, postcode);
				_metrics.RecordLookup(Endpoints.Collector, SafeGovUkId(result.Collector!.GovUkId), Outcomes.Success);

				var cacheEntryOptions = new DistributedCacheEntryOptions { AbsoluteExpiration = DateTimeOffset.UtcNow.Date.AddDays(90) };
				_cache.SetString(cacheKey, JsonConvert.SerializeObject(result), cacheEntryOptions);
			}

			return Ok(result);
		}
		catch (InvalidPostcodeException ex)
		{
			_logger.LogWarning(ex, "Invalid postcode provided: {Postcode}.", postcode);
			_metrics.RecordLookup(Endpoints.Collector, BinDaysMetrics.UnknownGovUkId, Outcomes.InvalidPostcode);
			return BadRequest("The supplied postcode is invalid.");
		}
		catch (UnsupportedCollectorException ex)
		{
			_logger.LogWarning(ex, "Unsupported collector {CollectorName} for gov.uk ID: {GovUkId}, postcode: {Postcode}.", ex.CollectorName, ex.GovUkId, postcode);

			// Not run through SafeGovUkId: by definition an unsupported collector is never
			// registered, so that gate would always collapse this to "unknown" and defeat the
			// point of the label. ex.GovUkId is scraped from gov.uk's own site content rather
			// than the unvalidated route parameter, so it's already bounded to real council ids.
			_metrics.RecordLookup(Endpoints.Collector, ex.GovUkId, Outcomes.UnsupportedCollector);
			return NotFound($"{ex.CollectorName} is not currently supported.");
		}
		catch (GovUkIdNotFoundException ex)
		{
			_logger.LogWarning(ex, "No gov.uk ID found for postcode: {Postcode}.", postcode);
			_metrics.RecordLookup(Endpoints.Collector, BinDaysMetrics.UnknownGovUkId, Outcomes.GovUkIdNotFound);
			return NotFound("No collector found for the specified postcode.");
		}
		catch (SupportedCollectorNotFoundException ex)
		{
			_logger.LogWarning(ex, "No supported collector found for gov.uk ID: {GovUkId}, postcode: {Postcode}.", ex.GovUkId, postcode);
			_metrics.RecordLookup(Endpoints.Collector, SafeGovUkId(ex.GovUkId), Outcomes.CollectorNotFound);
			return NotFound("No supported collector found for the specified postcode.");
		}
		catch (GovUkRateLimitedException ex)
		{
			_logger.LogWarning(ex, "Rate limited by gov.uk for postcode: {Postcode}.", postcode);
			_metrics.RecordLookup(Endpoints.Collector, BinDaysMetrics.UnknownGovUkId, Outcomes.RateLimited);
			return StatusCode(StatusCodes.Status429TooManyRequests, "Temporarily rate-limited by gov.uk. Please try again later.");
		}
		catch (Exception ex)
		{
			_logger.LogError(ex, "An unexpected error occurred while retrieving collector for postcode: {Postcode}.", postcode);
			_metrics.RecordLookup(Endpoints.Collector, BinDaysMetrics.UnknownGovUkId, Outcomes.Error);
			return StatusCode(StatusCodes.Status500InternalServerError, "An unexpected error occurred while fetching the collector for the specified postcode. Please try again later.");
		}
	}

	/// <summary>
	/// Gets addresses for a given gov.uk ID and postcode.
	/// </summary>
	/// <param name="govUkId">The gov.uk identifier for the collector.</param>
	/// <param name="postcode">The postcode to search addresses for.</param>
	/// <param name="clientSideResponse">The response from a previous client-side request, if applicable.</param>
	/// <returns>A response containing addresses, or an error response.</returns>
	[HttpPost]
	[Route("/{govUkId}/addresses")]
	public IActionResult GetAddresses(string govUkId, string postcode, [FromBody] ClientSideResponse? clientSideResponse)
	{
		postcode = ProcessingUtilities.FormatPostcode(postcode);

		var safeGovUkId = SafeGovUkId(govUkId);
		_metrics.RecordStep(Endpoints.Addresses, clientSideResponse != null);

		var cacheKey = $"addresses-{govUkId}-{FormatPostcodeForCacheKey(postcode)}";
		var cachedResponse = TryGetFromCache<GetAddressesResponse>(cacheKey, Endpoints.Addresses);

		if (cachedResponse != null)
		{
			_logger.LogInformation("Returning {AddressCount} cached addresses for gov.uk ID: {GovUkId}, postcode: {Postcode}.", cachedResponse.Addresses!.Count, govUkId, postcode);
			_metrics.RecordLookup(Endpoints.Addresses, safeGovUkId, Outcomes.CacheHit);
			return Ok(cachedResponse);
		}

		try
		{
			var result = _collectorService.GetAddresses(govUkId, postcode, clientSideResponse);

			// Cache result if successful and no next client-side request
			if (result.NextClientSideRequest == null)
			{
				_logger.WithJsonData("Addresses", result.Addresses)
					.LogInformation("Successfully retrieved {AddressCount} addresses for gov.uk ID: {GovUkId}, postcode: {Postcode}.", result.Addresses!.Count, govUkId, postcode);

				_metrics.RecordLookup(Endpoints.Addresses, safeGovUkId, Outcomes.Success);
				_metrics.RecordAddressesReturned(safeGovUkId, result.Addresses!.Count);

				var cacheEntryOptions = new DistributedCacheEntryOptions { AbsoluteExpiration = DateTimeOffset.UtcNow.Date.AddDays(30) };
				_cache.SetString(cacheKey, JsonConvert.SerializeObject(result), cacheEntryOptions);
			}

			return Ok(result);
		}
		catch (SupportedCollectorNotFoundException ex)
		{
			_logger.LogWarning(ex, "No supported collector found for gov.uk ID: {GovUkId}.", govUkId);
			_metrics.RecordLookup(Endpoints.Addresses, safeGovUkId, Outcomes.CollectorNotFound);
			return NotFound("No supported collector found for the specified gov.uk ID.");
		}
		catch (AddressesNotFoundException ex)
		{
			_logger.WithJsonData("ClientSideResponse", clientSideResponse)
				.LogWarning(ex, "No addresses found for gov.uk ID: {GovUkId}, postcode: {Postcode}.", govUkId, postcode);

			_metrics.RecordLookup(Endpoints.Addresses, safeGovUkId, Outcomes.AddressesNotFound);
			return NotFound("No addresses found for the specified postcode.");
		}
		catch (Exception ex)
		{
			_logger.WithJsonData("ClientSideResponse", clientSideResponse)
				.LogError(ex, "An unexpected error occurred while retrieving addresses for gov.uk ID: {GovUkId}, postcode: {Postcode}.", govUkId, postcode);

			_metrics.RecordLookup(Endpoints.Addresses, safeGovUkId, Outcomes.Error);
			return StatusCode(StatusCodes.Status500InternalServerError, "An unexpected error occurred while fetching addresses. Please try again later.");
		}
	}

	/// <summary>
	/// Gets bin days for a given gov.uk ID, postcode, and unique address identifier.
	/// </summary>
	/// <param name="govUkId">The gov.uk identifier for the collector.</param>
	/// <param name="postcode">The postcode of the address.</param>
	/// <param name="uid">The unique identifier of the address.</param>
	/// <param name="clientSideResponse">The response from a previous client-side request, if applicable.</param>
	/// <param name="version">The version of the collector.</param>
	/// <returns>A response containing bin days, or an error response.</returns>
	[HttpPost]
	[Route("/{govUkId}/bin-days")]
	public IActionResult GetBinDays(string govUkId, string postcode, string uid, [FromBody] ClientSideResponse? clientSideResponse, int version = 1)
	{
		postcode = ProcessingUtilities.FormatPostcode(postcode);

		var safeGovUkId = SafeGovUkId(govUkId);

		// Recorded before the version gate, so that rejected requests still count as load.
		_metrics.RecordStep(Endpoints.BinDays, clientSideResponse != null);

		// Check if the user is sending a request compatible with an old collector version.
		// Returns 410 (gone) response code to prompt user re-selection.
		try
		{
			var collector = _collectorService.GetCollector(govUkId);
			if (version != collector.Version)
			{
				_logger.LogInformation("Collector version mismatch for gov.uk ID: {GovUkId}, client: {ClientVersion}, current: {CurrentVersion}.", govUkId, version, collector.Version);
				_metrics.RecordVersionMismatch(safeGovUkId, version);
				_metrics.RecordLookup(Endpoints.BinDays, safeGovUkId, Outcomes.VersionMismatch);
				return StatusCode(StatusCodes.Status410Gone, "The collector version is out of date.");
			}
		}
		catch (SupportedCollectorNotFoundException ex)
		{
			_logger.LogWarning(ex, "No supported collector found for gov.uk ID: {GovUkId}.", govUkId);
			_metrics.RecordLookup(Endpoints.BinDays, safeGovUkId, Outcomes.CollectorNotFound);
			return NotFound("No supported collector found for the specified gov.uk ID.");
		}

		var cacheKey = $"bin-days-{govUkId}-{FormatPostcodeForCacheKey(postcode)}-{uid}";
		var cachedResponse = TryGetFromCache<GetBinDaysResponse>(cacheKey, Endpoints.BinDays);

		if (cachedResponse != null)
		{
			_logger.LogInformation("Returning {BinDayCount} cached bin days for gov.uk ID: {GovUkId}, postcode: {Postcode}, UID: {Uid}.", cachedResponse.BinDays!.Count, govUkId, postcode, uid);
			_metrics.RecordLookup(Endpoints.BinDays, safeGovUkId, Outcomes.CacheHit);
			return Ok(AddCollectorDetails(cachedResponse, _collectorService.GetCollector(govUkId), DateTimeOffset.UtcNow));
		}

		try
		{
			var address = new Address
			{
				Postcode = postcode,
				Uid = uid
			};

			var result = _collectorService.GetBinDays(govUkId, address, clientSideResponse);

			// Cache result if successful and no next client-side request
			if (result.NextClientSideRequest == null)
			{
				_logger.WithJsonData("BinDays", result.BinDays)
					.WithJsonData("Notices", result.Notices)
					.LogInformation("Successfully retrieved {BinDayCount} bin days and {NoticeCount} notice(s) for gov.uk ID: {GovUkId}, postcode: {Postcode}, UID: {Uid}.", result.BinDays!.Count, result.Notices?.Count ?? 0, govUkId, postcode, uid);

				LogBankHolidayConflicts(result.BinDays!, govUkId, postcode, uid);

				_metrics.RecordLookup(Endpoints.BinDays, safeGovUkId, Outcomes.Success);
				_metrics.RecordBinDaysReturned(safeGovUkId, result.BinDays!.Count);

				var cacheEntryOptions = new DistributedCacheEntryOptions { AbsoluteExpiration = GetBinDaysCacheExpiration(result.BinDays!, DateTimeOffset.UtcNow) };
				_cache.SetString(cacheKey, JsonConvert.SerializeObject(result), cacheEntryOptions);
			}

			return Ok(AddCollectorDetails(result, _collectorService.GetCollector(govUkId), DateTimeOffset.UtcNow));
		}
		catch (SupportedCollectorNotFoundException ex)
		{
			_logger.LogWarning(ex, "No supported collector found for gov.uk ID: {GovUkId}.", govUkId);
			_metrics.RecordLookup(Endpoints.BinDays, safeGovUkId, Outcomes.CollectorNotFound);
			return NotFound("No supported collector found for the specified gov.uk ID.");
		}
		catch (BinDaysNotFoundException ex)
		{
			_logger.WithJsonData("ClientSideResponse", clientSideResponse)
				.LogWarning(ex, "No bin days found for gov.uk ID: {GovUkId}, postcode: {Postcode}, UID: {Uid}.", govUkId, postcode, uid);

			_metrics.RecordLookup(Endpoints.BinDays, safeGovUkId, Outcomes.BinDaysNotFound);
			return NotFound("No bin days found for the specified address.");
		}
		catch (AllBinDaysUnmatchedException ex)
		{
			_logger.LogError(ex, "All bin days matched no bin types for gov.uk ID: {GovUkId}, postcode: {Postcode}, UID: {Uid}. The collector's bin type keys are likely out of date.", govUkId, postcode, uid);
			_metrics.RecordLookup(Endpoints.BinDays, safeGovUkId, Outcomes.BinDaysUnmatched);
			return StatusCode(StatusCodes.Status500InternalServerError, "An unexpected error occurred while fetching bin days. Please try again later.");
		}
		catch (Exception ex)
		{
			_logger.WithJsonData("ClientSideResponse", clientSideResponse)
				.LogError(ex, "An unexpected error occurred while retrieving bin days for gov.uk ID: {GovUkId}, postcode: {Postcode}, UID: {Uid}.", govUkId, postcode, uid);

			_metrics.RecordLookup(Endpoints.BinDays, safeGovUkId, Outcomes.Error);
			return StatusCode(StatusCodes.Status500InternalServerError, "An unexpected error occurred while fetching bin days. Please try again later.");
		}
	}

}
