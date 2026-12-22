namespace BinDays.Api.IntegrationTests.Collectors.Councils;

using BinDays.Api.Collectors.Collectors.Councils;
using BinDays.Api.IntegrationTests.Helpers;
using System.Threading.Tasks;
using Xunit;
using Xunit.Abstractions;

public class BlackpoolBoroughCouncilTests
{
	private readonly IntegrationTestClient _client;
	private readonly ITestOutputHelper _outputHelper;
	private static readonly string _govUkId = new BlackpoolBoroughCouncil().GovUkId;

	public BlackpoolBoroughCouncilTests(ITestOutputHelper outputHelper)
	{
		_outputHelper = outputHelper;
		_client = new IntegrationTestClient(outputHelper);
	}

	[Theory]
	[InlineData("FY2 0PP", 23)]
	[InlineData("FY2 0PP", 0, "100010838697;52 Washington Avenue, Blackpool, FY2 0PP", 1)]
	[InlineData("FY4 4PA", 0, "100010821243;286 Newhouse Road, , FY4 4PA", 1)]
	[InlineData("FY2 0HE", 0, "100010834895;8 Stronsay Place, , FY2 0HE", 1)]
	public async Task GetBinDaysTest(string postcode, int addressIndex = 0, string? pinnedUid = null, int? pinnedVersion = null)
	{
		await TestSteps.EndToEnd(
			_client,
			postcode,
			_govUkId,
			_outputHelper,
			addressIndex,
			pinnedUid: pinnedUid,
			pinnedVersion: pinnedVersion
		);
	}
}
