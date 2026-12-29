namespace BinDays.Api.Collectors.Collectors.Vendors;

using BinDays.Api.Collectors.Models;
using BinDays.Api.Collectors.Utilities;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Base collector implementation for councils whose waste service is run by Publica, using its
/// Salesforce waste collection enquiry form.
/// </summary>
internal abstract partial class PublicaCollectorBase : GovUkCollectorBase, ICollector
{
	/// <inheritdoc/>
	public abstract string Name { get; }

	/// <inheritdoc/>
	public abstract Uri WebsiteUrl { get; }

	/// <summary>
	/// Gets the base URL of the council's Salesforce site (e.g. "https://community.westoxon.gov.uk").
	/// </summary>
	protected abstract string BaseUrl { get; }

	/// <summary>
	/// Gets the code that identifies the council to the collection flow (e.g. "WOD").
	/// </summary>
	protected abstract string ClientCode { get; }

	/// <summary>
	/// Gets the list of bin types for this collector.
	/// </summary>
	protected abstract IReadOnlyCollection<Bin> BinTypes { get; }

	/// <summary>
	/// Gets the most addresses to return for a postcode. The council's limit is 100, and some
	/// postcodes have more than 50 addresses.
	/// </summary>
	protected virtual int AddressPageSize => 100;

	/// <summary>
	/// Gets whether a results screen without the collections table is an error, rather than an
	/// address without collections.
	/// </summary>
	protected virtual bool RequiresResultsTable => true;

	/// <summary>
	/// The path of the waste collection enquiry page.
	/// </summary>
	private const string _enquiryPagePath = "/s/waste-collection-enquiry";

	/// <summary>
	/// The Property record fields requested to look up the property's UPRN.
	/// </summary>
	private static readonly string[] _uprnFields = ["Property__c.UPRN__c"];

	/// <summary>
	/// Regex for extracting the Salesforce framework UID from the page content.
	/// </summary>
	[GeneratedRegex(@"""fwuid"":""(?<fwuid>[^""]+)""")]
	private static partial Regex FwuidRegex();

	/// <summary>
	/// Regex for extracting the Salesforce application ID from the page content.
	/// </summary>
	[GeneratedRegex(@"APPLICATION@markup://siteforce:communityApp"":""(?<appId>[^""]+)""")]
	private static partial Regex AppIdRegex();

	/// <inheritdoc/>
	public GetAddressesResponse GetAddresses(string postcode, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the session tokens
		if (clientSideResponse == null)
		{
			var clientSideRequest = CreateInitialRequest();

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Prepare client-side request for getting addresses
		else if (clientSideResponse.RequestId == 1)
		{
			var (requestCookies, fwuid, appId) = ExtractSessionTokens(clientSideResponse);

			var lookupMessage = JsonSerializer.Serialize(new
			{
				actions = new[]
				{
					new
					{
						descriptor = "aura://LookupController/ACTION$lookup",
						@params = new
						{
							objectApiName = "Case",
							fieldApiName = "Property__c",
							pageSize = AddressPageSize,
							q = postcode,
							searchType = "TypeAhead",
							body = new
							{
								sourceRecord = new
								{
									apiName = "Case",
									fields = new
									{
										Id = (object?)null,
									},
								},
							},
						},
					},
				},
			});

			var messageBody = BuildAuraFormData(lookupMessage, fwuid, appId);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{BaseUrl}/s/sfsites/aura?r=9&aura.Lookup.lookup=1",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
					{ "cookie", requestCookies },
				},
				Body = messageBody,
			};

			var getAddressesResponse = new GetAddressesResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getAddressesResponse;
		}
		// Process addresses from response
		else if (clientSideResponse.RequestId == 2)
		{
			using var document = JsonDocument.Parse(clientSideResponse.Content);
			var actions = document.RootElement.GetProperty("actions");
			var lookupResults = actions[0]
				.GetProperty("returnValue")
				.GetProperty("lookupResults")
				.GetProperty("Property__c")
				.GetProperty("records");

			// Iterate through each address, and create a new address object
			var addresses = new List<Address>();
			foreach (var record in lookupResults.EnumerateArray())
			{
				var uid = record.GetProperty("id").GetString()!;
				var property = record.GetProperty("fields").GetProperty(nameof(Name)).GetProperty("value").GetString()!;

				var address = new Address
				{
					Property = property,
					Postcode = postcode,
					Uid = uid,
				};

				addresses.Add(address);
			}

			var getAddressesResponse = new GetAddressesResponse
			{
				Addresses = [.. addresses],
			};

			return getAddressesResponse;
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <inheritdoc/>
	public GetBinDaysResponse GetBinDays(Address address, ClientSideResponse? clientSideResponse)
	{
		// Prepare client-side request for getting the session tokens
		if (clientSideResponse == null)
		{
			var clientSideRequest = CreateInitialRequest();

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for getting the property's UPRN, which the collection flow now requires
		else if (clientSideResponse.RequestId == 1)
		{
			var (requestCookies, fwuid, appId) = ExtractSessionTokens(clientSideResponse);

			var recordMessage = JsonSerializer.Serialize(new
			{
				actions = new[]
				{
					new
					{
						descriptor = "aura://RecordUiController/ACTION$getRecordWithFields",
						@params = new
						{
							recordId = address.Uid,
							fields = Array.Empty<string>(),
							optionalFields = _uprnFields,
						},
					},
				},
			});

			var messageBody = BuildAuraFormData(recordMessage, fwuid, appId);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 2,
				Url = $"{BaseUrl}/s/sfsites/aura?r=4&aura.RecordUi.getRecordWithFields=1",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
					{ "cookie", requestCookies },
				},
				Body = messageBody,
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "fwuid", fwuid },
						{ "appId", appId },
						{ "cookie", requestCookies },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for starting the collection flow for the UPRN
		else if (clientSideResponse.RequestId == 2)
		{
			using var document = JsonDocument.Parse(clientSideResponse.Content);
			var uprn = document.RootElement.GetProperty("actions")[0]
				.GetProperty("returnValue")
				.GetProperty("fields")
				.GetProperty("UPRN__c")
				.GetProperty("value")
				// UPRN__c is a number field, so Salesforce can serialise it with a fraction or exponent (e.g. 1.0E11)
				.GetDouble();

			var fwuid = clientSideResponse.Options.Metadata["fwuid"];
			var appId = clientSideResponse.Options.Metadata["appId"];
			var requestCookies = clientSideResponse.Options.Metadata["cookie"];

			var flowArguments = JsonSerializer.Serialize(new[]
			{
				new { name = "vClientCode", type = "String", value = ClientCode },
				new { name = "vUPRN", type = "String", value = uprn.ToString("0", CultureInfo.InvariantCulture) },
			});

			var startFlowMessage = JsonSerializer.Serialize(new
			{
				actions = new[]
				{
					new
					{
						descriptor = "aura://FlowRuntimeConnectController/ACTION$startFlow",
						@params = new
						{
							flowDevName = "WebFormAlloyWasteCollectionEnquiry",
							arguments = flowArguments,
						},
					},
				},
			});

			var messageBody = BuildAuraFormData(startFlowMessage, fwuid, appId);

			var clientSideRequest = new ClientSideRequest
			{
				RequestId = 3,
				Url = $"{BaseUrl}/s/sfsites/aura?r=5&aura.FlowRuntimeConnect.startFlow=1",
				Method = "POST",
				Headers = new()
				{
					{ "user-agent", Constants.UserAgent },
					{ "content-type", Constants.FormUrlEncoded },
					{ "cookie", requestCookies },
				},
				Body = messageBody,
				Options = new ClientSideOptions
				{
					Metadata =
					{
						{ "fwuid", fwuid },
						{ "appId", appId },
						{ "cookie", requestCookies },
					},
				},
			};

			var getBinDaysResponse = new GetBinDaysResponse
			{
				NextClientSideRequest = clientSideRequest,
			};

			return getBinDaysResponse;
		}
		// Prepare client-side request for continuing the collection flow past its first commit step
		else if (clientSideResponse.RequestId == 3)
		{
			return CreateNavigateResponse(4, clientSideResponse);
		}
		// Prepare client-side request for continuing the collection flow past its second commit step
		else if (clientSideResponse.RequestId == 4)
		{
			return CreateNavigateResponse(5, clientSideResponse);
		}
		// Process bin days from response
		else if (clientSideResponse.RequestId == 5)
		{
			using var document = JsonDocument.Parse(clientSideResponse.Content);
			var fields = document.RootElement.GetProperty("actions")[0]
				.GetProperty("returnValue")
				.GetProperty("response")
				.GetProperty("fields");

			var hasResultsTable = false;
			string? dataJson = null;
			// Iterate through each field to find the bin data JSON
			foreach (var field in fields.EnumerateArray())
			{
				if (field.GetProperty("name").GetString() == "FlowShowTableFromJson1")
				{
					hasResultsTable = true;
					dataJson = field.GetProperty("inputs")[3].GetProperty("value").GetString();
					break;
				}
			}

			if (!hasResultsTable && RequiresResultsTable)
			{
				throw new InvalidOperationException("Unexpected collection results screen.");
			}

			var binDays = new List<BinDay>();
			if (!string.IsNullOrWhiteSpace(dataJson))
			{
				using var dataDocument = JsonDocument.Parse(dataJson);

				// Iterate through each bin day, and create a new bin day object
				foreach (var row in dataDocument.RootElement.EnumerateArray())
				{
					var service = row.GetProperty("col1").GetString()!;
					var dateString = row.GetProperty("col2").GetString()!;

					var date = DateUtilities.ParseRelativeDateOrInferYear(dateString, "ddd, d MMMM");

					var matchedBins = ProcessingUtilities.GetMatchingBins(BinTypes, service);

					var binDay = new BinDay
					{
						Date = date,
						Address = address,
						Bins = matchedBins,
					};

					binDays.Add(binDay);
				}
			}

			var getBinDaysResponse = new GetBinDaysResponse
			{
				BinDays = ProcessingUtilities.ProcessBinDays(binDays),
			};

			return getBinDaysResponse;
		}

		// Throw exception for invalid request
		throw new InvalidOperationException("Invalid client-side request.");
	}

	/// <summary>
	/// Creates the initial client-side request for session initialization.
	/// </summary>
	private ClientSideRequest CreateInitialRequest() =>
		new()
		{
			RequestId = 1,
			Url = $"{BaseUrl}{_enquiryPagePath}",
			Method = "GET",
		};

	/// <summary>
	/// Extracts the session tokens from the initial page response.
	/// </summary>
	private static (string cookie, string fwuid, string appId) ExtractSessionTokens(ClientSideResponse clientSideResponse)
	{
		var setCookieHeader = clientSideResponse.Headers["set-cookie"];
		var cookie = ProcessingUtilities.ParseSetCookieHeaderForRequestCookie(setCookieHeader);
		var fwuid = FwuidRegex().Match(clientSideResponse.Content).Groups["fwuid"].Value;
		var appId = AppIdRegex().Match(clientSideResponse.Content).Groups["appId"].Value;
		return (cookie, fwuid, appId);
	}

	/// <summary>
	/// Extracts the serialized state from the response and creates a navigateFlow response
	/// that continues the flow past its next commit step.
	/// </summary>
	private GetBinDaysResponse CreateNavigateResponse(int requestId, ClientSideResponse clientSideResponse)
	{
		var serializedState = GetSerializedState(clientSideResponse.Content);

		var clientSideRequest = CreateNavigateRequest(
			requestId,
			serializedState,
			clientSideResponse.Options.Metadata["fwuid"],
			clientSideResponse.Options.Metadata["appId"],
			clientSideResponse.Options.Metadata["cookie"]
		);

		var getBinDaysResponse = new GetBinDaysResponse
		{
			NextClientSideRequest = clientSideRequest,
		};

		return getBinDaysResponse;
	}

	/// <summary>
	/// Extracts the serialized encoded state from a Salesforce Aura response.
	/// </summary>
	private static string GetSerializedState(string content)
	{
		using var document = JsonDocument.Parse(content);
		return document.RootElement.GetProperty("actions")[0]
			.GetProperty("returnValue")
			.GetProperty("response")
			.GetProperty("serializedEncodedState")
			.GetString()!;
	}

	/// <summary>
	/// Builds the form-encoded Aura request body with the provided message and context.
	/// </summary>
	private static string BuildAuraFormData(string message, string fwuid, string appId)
	{
		var auraContext = JsonSerializer.Serialize(new
		{
			mode = "PROD",
			fwuid,
			app = "siteforce:communityApp",
			loaded = new Dictionary<string, string>
			{
				{ "APPLICATION@markup://siteforce:communityApp", appId },
			},
			dn = Array.Empty<string>(),
			globals = new { },
			uad = true,
		});

		return ProcessingUtilities.ConvertDictionaryToFormData(new()
		{
			{ "message", message },
			{ "aura.context", auraContext },
			{ "aura.pageURI", _enquiryPagePath },
			{ "aura.token", "null" },
		});
	}

	/// <summary>
	/// Creates a navigateFlow request that continues the flow from the provided state.
	/// </summary>
	private ClientSideRequest CreateNavigateRequest(
		int requestId,
		string serializedState,
		string fwuid,
		string appId,
		string cookie)
	{
		var navigateMessage = JsonSerializer.Serialize(new
		{
			actions = new[]
			{
				new
				{
					descriptor = "aura://FlowRuntimeConnectController/ACTION$navigateFlow",
					@params = new
					{
						request = new
						{
							action = "CONTINUE_AFTER_COMMIT",
							serializedState,
							fields = Array.Empty<object>(),
						},
					},
				},
			},
		});

		var messageBody = BuildAuraFormData(navigateMessage, fwuid, appId);

		var clientSideRequest = new ClientSideRequest
		{
			RequestId = requestId,
			// The 'r' parameter is offset by 8 to match the Salesforce Aura framework's expected request sequence numbering
			Url = $"{BaseUrl}/s/sfsites/aura?r={requestId + 8}&aura.FlowRuntimeConnect.navigateFlow=1",
			Method = "POST",
			Headers = new()
			{
				{ "user-agent", Constants.UserAgent },
				{ "content-type", Constants.FormUrlEncoded },
				{ "cookie", cookie },
			},
			Body = messageBody,
			Options = new ClientSideOptions
			{
				Metadata =
				{
					{ "fwuid", fwuid },
					{ "appId", appId },
					{ "cookie", cookie },
				},
			},
		};

		return clientSideRequest;
	}
}
