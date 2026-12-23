namespace BinDays.Api.Collectors.Models;

/// <summary>
/// Represents the response from a bin day lookup request.
/// This response can either contain the next client-side request to be made,
/// or the final list of bin days found.
/// </summary>
public sealed class GetBinDaysResponse
{
	/// <summary>
	/// Gets the next client-side request to be made, if further requests are required.
	/// </summary>
	public ClientSideRequest? NextClientSideRequest { get; init; }

	/// <summary>
	/// Gets the list of bin days found, if no further client-side requests are required.
	/// </summary>
	public IReadOnlyCollection<BinDay>? BinDays { get; init; }

	/// <summary>
	/// Gets the council's notices about its collections, if it publishes any, returned alongside the bin days.
	/// </summary>
	public IReadOnlyCollection<Notice>? Notices { get; init; }

	/// <summary>
	/// Gets the last date the collector is in preview, returned alongside the bin days, or null if it has none. The date
	/// may be in the past, which means the preview has ended.
	/// Set by the API from <see cref="Collectors.ICollector.PreviewUntil"/>, not by collectors, and never cached.
	/// </summary>
	public DateOnly? PreviewUntil { get; init; }
}
