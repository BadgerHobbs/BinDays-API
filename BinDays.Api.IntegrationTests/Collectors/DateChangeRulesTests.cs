namespace BinDays.Api.IntegrationTests.Collectors;

using BinDays.Api.Collectors.Collectors;
using BinDays.Api.Collectors.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Xunit;

/// <summary>
/// Tests that the collection date changes written into collectors follow the rules on <see cref="DateChange"/>.
/// </summary>
/// <remarks>
/// Lists are found by type, so any field or property holding date changes is checked. Changes a collector reads from
/// the council's own page at lookup time can't be checked here.
/// </remarks>
public sealed class DateChangeRulesTests
{
	/// <summary>
	/// The binding flags for finding every field and property a collector declares or inherits.
	/// </summary>
	private const BindingFlags _memberFlags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

	/// <summary>
	/// Gets the name of every collector with date changes written into it.
	/// </summary>
	public static TheoryData<string> CollectorNames =>
	[
		.. typeof(ICollector).Assembly.GetTypes()
			.Where(type => type.IsClass && !type.IsAbstract && type.IsAssignableTo(typeof(ICollector)) && GetDateChangeLists(type).Any())
			.Select(type => type.Name),
	];

	[Theory]
	[MemberData(nameof(CollectorNames))]
	public void DateChanges_FollowTheRules(string collectorName)
	{
		var collectorType = typeof(ICollector).Assembly.GetTypes().Single(type => type.Name == collectorName);

		foreach (var dateChanges in GetDateChangeLists(collectorType))
		{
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

	/// <summary>
	/// Gets every list of date changes held in a collector's fields and properties.
	/// </summary>
	/// <param name="collectorType">The collector type.</param>
	/// <returns>The lists of date changes.</returns>
	private static IEnumerable<IReadOnlyCollection<DateChange>> GetDateChangeLists(Type collectorType)
	{
		var collector = Activator.CreateInstance(collectorType);

		var fieldValues = collectorType.GetFields(_memberFlags)
			.Where(field => field.FieldType == typeof(IReadOnlyCollection<DateChange>))
			.Select(field => field.GetValue(collector));

		var propertyValues = collectorType.GetProperties(_memberFlags)
			.Where(property => property.PropertyType == typeof(IReadOnlyCollection<DateChange>))
			.Select(property => property.GetValue(collector));

		return fieldValues.Concat(propertyValues).OfType<IReadOnlyCollection<DateChange>>();
	}
}
