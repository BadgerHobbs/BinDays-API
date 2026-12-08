namespace BinDays.Api.IntegrationTests.Controllers;

using BinDays.Api.Collectors.Models;
using BinDays.Api.Controllers;
using System;
using Xunit;

/// <summary>
/// Tests that <see cref="CollectorsController.RemoveExpiredNotices"/> stops returning a notice once its last date has
/// passed in the UK.
/// </summary>
public sealed class CollectorsControllerNoticeTests
{
	private static readonly Address _address = new() { Postcode = "AB1 2CD", Uid = "1" };

	[Theory]
	[InlineData("2027-01-31T12:00:00Z", true)] // Last day
	[InlineData("2027-01-31T23:30:00Z", true)] // Still the last day in the UK (GMT)
	[InlineData("2027-02-01T00:30:00Z", false)] // Day after
	public void RemoveExpiredNotices_KeepsNoticesUntilTheirLastDate(string utcNow, bool expectNotice)
	{
		var response = CreateResponse(new DateOnly(2027, 1, 31));

		var result = CollectorsController.RemoveExpiredNotices(response, DateTimeOffset.Parse(utcNow));

		Assert.Equal(expectNotice, result.Notices != null);
		Assert.Same(response.BinDays, result.BinDays);
	}

	[Fact]
	public void RemoveExpiredNotices_UsesUkDateDuringSummerTime()
	{
		// 23:30 UTC on 30 June is 00:30 on 1 July in the UK, so a notice ending on 30 June has expired.
		var response = CreateResponse(new DateOnly(2027, 6, 30));

		var result = CollectorsController.RemoveExpiredNotices(response, DateTimeOffset.Parse("2027-06-30T23:30:00Z"));

		Assert.Null(result.Notices);
	}

	[Fact]
	public void RemoveExpiredNotices_ReturnsResponseWithoutNoticesUnchanged()
	{
		var response = new GetBinDaysResponse { BinDays = [] };

		var result = CollectorsController.RemoveExpiredNotices(response, DateTimeOffset.UtcNow);

		Assert.Same(response, result);
	}

	private static GetBinDaysResponse CreateResponse(DateOnly until) => new()
	{
		BinDays =
		[
			new() { Date = new DateOnly(2027, 1, 4), Address = _address, Bins = [] },
		],
		Notices =
		[
			new() { Text = "Christmas 2026 collections move one day later.", Url = new("https://www.example.gov.uk/"), Until = until },
		],
	};
}
