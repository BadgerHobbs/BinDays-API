namespace BinDays.Api.Collectors.Utilities;

using BinDays.Api.Collectors.Models;
using System;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Provides utility methods for councils using the Granicus AchieveForms platform, which only runs a lookup
/// when given a token issued for the form the lookup belongs to.
/// </summary>
/// <remarks>
/// The first request must be for the form's page (request ID 1), followed by the token request (request ID 2).
/// The token can then be used for all of the form's lookups, sent as "lookupContextToken" with the same cookies.
/// </remarks>
public static partial class AchieveFormsUtilities
{
	/// <summary>
	/// Regex for the ticket on the form's page, which is exchanged for the lookup token.
	/// </summary>
	[GeneratedRegex(@"""lookupLoadTicket""\s*:\s*""(?<ticket>[^""]+)""")]
	private static partial Regex LookupTicketRegex();

	/// <summary>
	/// Regex for the form's URI on the form's page.
	/// </summary>
	[GeneratedRegex(@"""form_uri""\s*:\s*""(?<formUri>[^""]+)""")]
	private static partial Regex FormUriRegex();

	/// <summary>
	/// Regex for the session ID on the form's page.
	/// </summary>
	[GeneratedRegex(@"sid=(?<sid>[a-f0-9]+)")]
	private static partial Regex SessionIdRegex();

	/// <summary>
	/// Creates the client-side request for getting the lookup token, from the response for the form's page.
	/// </summary>
	/// <param name="baseUrl">The base URL of the council's AchieveForms site.</param>
	/// <param name="clientSideResponse">The client-side response for the form's page.</param>
	/// <param name="requestId">The request ID to use, for forms needing more than one request to reach their page.</param>
	/// <returns>The client-side request for the lookup token, carrying the session cookies ("cookie") and ID ("sid") as metadata.</returns>
	public static ClientSideRequest CreateLookupTokenRequest(string baseUrl, ClientSideResponse clientSideResponse, int requestId = 2)
	{
		var ticketMatch = LookupTicketRegex().Match(clientSideResponse.Content);

		// Councils replace the form with a notice while it is offline
		if (!ticketMatch.Success)
		{
			throw new InvalidOperationException("The form's page has no lookup ticket, so the council's form is likely offline.");
		}

		var ticket = ticketMatch.Groups["ticket"].Value;
		var formUri = FormUriRegex().Match(clientSideResponse.Content).Groups["formUri"].Value.Replace(@"\/", "/");
		var cookies = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(clientSideResponse.Headers["set-cookie"]);

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
			Url = $"{baseUrl}/apibroker/issueContextToken?ctxType=form&uri={Uri.EscapeDataString(formUri)}&lookupLoadTicket={ticket}",
			Method = "GET",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "cookie", cookies },
			},
			Options = new ClientSideOptions
			{
				Metadata =
				{
					{ "cookie", cookies },
					{ "sid", SessionIdRegex().Match(clientSideResponse.Content).Groups["sid"].Value },
				},
			},
		};

		return clientSideRequest;
	}

	/// <summary>
	/// Gets the session cookies and lookup token from the response for the lookup token.
	/// </summary>
	/// <param name="clientSideResponse">The client-side response for the lookup token.</param>
	/// <returns>The session cookies and lookup token.</returns>
	public static (string Cookies, string LookupToken) GetLookupSession(ClientSideResponse clientSideResponse)
	{
		using var jsonDoc = JsonDocument.Parse(clientSideResponse.Content);
		var lookupToken = jsonDoc.RootElement.GetProperty("lookupContextToken").GetString()!;

		return (clientSideResponse.Options.Metadata["cookie"], lookupToken);
	}
}
