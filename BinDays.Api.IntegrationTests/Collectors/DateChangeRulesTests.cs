namespace BinDays.Api.IntegrationTests.Collectors;

using BinDays.Api.Collectors.Collectors;
using System;
using System.Linq;
using Xunit;

/// <summary>
/// Tests that the collection date changes every collector declares follow the rules on <see cref="IHasDateChanges"/>.
/// </summary>
public sealed class DateChangeRulesTests
{
	/// <summary>
	/// Gets the name of every collector that declares date changes.
	/// </summary>
	public static TheoryData<string> CollectorNames =>
	[
		.. typeof(IHasDateChanges).Assembly.GetTypes()
			.Where(type => type.IsClass && type.IsAssignableTo(typeof(IHasDateChanges)))
			.Select(type => type.Name),
	];

	[Theory]
	[MemberData(nameof(CollectorNames))]
	public void DateChanges_FollowTheRules(string collectorName)
	{
		var collectorType = typeof(IHasDateChanges).Assembly.GetTypes().Single(type => type.Name == collectorName);
		var dateChanges = ((IHasDateChanges)Activator.CreateInstance(collectorType)!).DateChanges;
		var fromDates = dateChanges.Select(dateChange => dateChange.From).ToHashSet();

		// A revised date must never also be a scheduled date, so a council correcting its own lookup can't cause a double move
		Assert.All(dateChanges, dateChange => Assert.DoesNotContain(dateChange.To, fromDates));

		// Each bin collected on a scheduled date must move to one revised date only
		foreach (var sameDateChanges in dateChanges.GroupBy(dateChange => dateChange.From))
		{
			if (sameDateChanges.Any(dateChange => dateChange.Bins == null))
			{
				Assert.Single(sameDateChanges);
			}
			else
			{
				var bins = sameDateChanges.SelectMany(dateChange => dateChange.Bins!).ToList();
				Assert.Equal(bins.Count, bins.Distinct().Count());
			}
		}
	}
}
