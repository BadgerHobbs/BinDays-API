namespace BinDays.Api.IntegrationTests.Collectors;

using BinDays.Api.Collectors.Collectors;
using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Services;
using BinDays.Api.Controllers;
using BinDays.Api.IntegrationTests.Helpers;
using BinDays.Api.Services;
using BinDays.Api.Telemetry;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Newtonsoft.Json.Linq;
using System;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Xunit;

/// <summary>
/// Tests that <see cref="ICollector.PreviewUntil"/> reaches the app, including from responses cached by an earlier
/// version of the API.
/// </summary>
public sealed class CollectorPreviewTests
{
	[Fact]
	public async Task GetCollectors_ReturnsPreviewUntilForEveryCollector()
	{
		using var client = BinDaysApiFactory.CreateClient();

		var collectors = await client.GetFromJsonAsync<JsonElement>("/collectors");

		Assert.All(collectors.EnumerateArray(), collector => Assert.True(collector.TryGetProperty("previewUntil", out _)));
	}

	[Fact]
	public void PreviewUntil_IsSentAsADate()
	{
		Assert.Equal("2027-03-31", SerializeForApp(CreateResponse()).GetProperty("previewUntil").GetString());
	}

	[Theory]
	[InlineData(null)] // Cached before the property existed
	[InlineData("2020-01-01")] // Cached before the date changed
	public void PreviewUntil_IsCurrentWhenTheCollectorIsCached(string? cachedPreviewUntil)
	{
		// The cache stores the collector as JSON with its type, as in CollectorsController
		var cached = JObject.Parse(Newtonsoft.Json.JsonConvert.SerializeObject(CreateResponse()));
		var collector = (JObject)cached["Collector"]!;

		if (cachedPreviewUntil == null)
		{
			collector.Remove("PreviewUntil");
		}
		else
		{
			collector["PreviewUntil"] = cachedPreviewUntil;
		}

		var response = Newtonsoft.Json.JsonConvert.DeserializeObject<GetCollectorResponse>(cached.ToString())!;

		Assert.Equal("2027-03-31", SerializeForApp(response).GetProperty("previewUntil").GetString());
	}

	[Theory]
	[InlineData(null)] // Not cached
	[InlineData("{0}")] // Cached before the property existed
	[InlineData("{0},\"PreviewUntil\":\"2020-01-01\"")] // Cached with a different date
	public void GetBinDays_ReturnsTheCurrentDateAndNotices(string? cachedFormat)
	{
		var cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

		if (cachedFormat != null)
		{
			var binDays = Newtonsoft.Json.JsonConvert.SerializeObject(new PreviewCollector().GetBinDays(new() { Postcode = "AB1 2CD", Uid = "1" }, null));
			cache.SetString("bin-days-preview-collector-AB12CD-1", "{" + string.Format(cachedFormat, binDays[1..^1]) + "}");
		}

		var result = CreateController(cache).GetBinDays("preview-collector", "AB1 2CD", "1", null);

		var response = Assert.IsType<GetBinDaysResponse>(Assert.IsType<OkObjectResult>(result).Value);
		Assert.Equal(new DateOnly(2027, 3, 31), response.PreviewUntil);
		Assert.Single(response.BinDays!);
		Assert.Contains(response.Notices!, notice => notice.Text == "Collections are changing.");
	}

	[Fact]
	public void GetBinDays_DoesNotCacheTheDate()
	{
		var cache = new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions()));

		CreateController(cache).GetBinDays("preview-collector", "AB1 2CD", "1", null);

		var cached = JObject.Parse(cache.GetString("bin-days-preview-collector-AB12CD-1")!);
		Assert.Equal(JTokenType.Null, cached["PreviewUntil"]!.Type);
	}

	[Fact]
	public void AddCollectorDetails_LeavesClientSideRequestsUnchanged()
	{
		var response = new GetBinDaysResponse
		{
			NextClientSideRequest = new() { RequestId = 1, Url = "https://www.example.gov.uk/", Method = "GET" },
		};

		Assert.Same(response, CollectorsController.AddCollectorDetails(response, new PreviewCollector(), DateTimeOffset.UtcNow));
	}

	private static CollectorsController CreateController(IDistributedCache cache)
	{
		var metrics = new BinDaysMetrics();
		var collectorService = new CollectorService([new PreviewCollector()], NullLogger<CollectorService>.Instance, metrics);
		var bankHolidayService = new BankHolidayService(Mock.Of<IHttpClientFactory>(), NullLogger<BankHolidayService>.Instance);

		return new(collectorService, NullLogger<CollectorsController>.Instance, cache, metrics, bankHolidayService);
	}

	private static GetCollectorResponse CreateResponse() => new() { Collector = new PreviewCollector() };

	private static JsonElement SerializeForApp(GetCollectorResponse response) =>
		JsonSerializer.SerializeToElement(response, JsonSerializerOptions.Web).GetProperty("collector");

	/// <summary>
	/// A collector that is in preview.
	/// </summary>
	private sealed class PreviewCollector : ICollector
	{
		public string Name { get; } = "Preview Collector";

		public Uri WebsiteUrl { get; } = new("https://www.example.gov.uk/");

		public string GovUkId { get; } = "preview-collector";

		public Uri GovUkUrl { get; } = new("https://www.gov.uk/rubbish-collection-day/preview-collector");

		public int Version { get; } = 1;

		public DateOnly? PreviewUntil { get; } = new(2027, 3, 31);

		public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse) => throw new NotImplementedException();

		public GetBinDaysResponse GetBinDays(Address address, ClientSideResponse? clientSideResponse) => new()
		{
			BinDays =
			[
				new() { Date = new DateOnly(2099, 1, 5), Address = address, Bins = [new() { Name = "General Waste", Colour = BinColour.Black, Keys = [] }] },
			],
			Notices =
			[
				new() { Text = "Collections are changing.", Url = WebsiteUrl, Until = new DateOnly(2099, 1, 31) },
			],
		};
	}
}
