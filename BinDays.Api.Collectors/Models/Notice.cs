namespace BinDays.Api.Collectors.Models;

/// <summary>
/// Model which represents a notice the council publishes about its collections, such as Christmas and New Year
/// changes that its address lookup doesn't show.
/// </summary>
public sealed class Notice
{
	/// <summary>
	/// Gets the notice text, as plain text in the council's own words.
	/// </summary>
	required public string Text { get; init; }

	/// <summary>
	/// Gets the URL of the council page the notice was taken from.
	/// </summary>
	required public Uri Url { get; init; }

	/// <summary>
	/// Gets the first date the notice affects, if the council states one.
	/// </summary>
	public DateOnly? From { get; init; }

	/// <summary>
	/// Gets the last date the notice applies to, after which it is no longer shown.
	/// </summary>
	required public DateOnly Until { get; init; }
}
