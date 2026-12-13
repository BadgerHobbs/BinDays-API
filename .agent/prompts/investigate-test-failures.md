# Task: Investigate Integration Test Failures

You are investigating integration test failures for the BinDays API project. Scheduled daily integration tests have failed, and you need to analyse each failure and create GitHub issues.

**IMPORTANT: This is a fully automated, non-interactive task running in a CI/CD pipeline.** There is NO user present to answer questions, provide clarification, or give approval. You cannot ask for help or confirmation - you must make all decisions autonomously and complete the entire task independently.

**Completion criteria:** Your task is complete ONLY when `gh issue create` has succeeded for every failure where `needsInvestigation` is `true`. Do not end your turn after describing a plan — execute it fully. An automated check runs after you finish and fails the pipeline if any expected issue is missing.

## Input

The file `failure-context.json` in the repository root contains:

- `runId`: the workflow run ID
- `runUrl`: link to the failed GitHub Actions workflow run
- `failures`: array of objects with `councilName`, `logs`, and `needsInvestigation`

Only process failures where `needsInvestigation` is `true`. Failures marked `false` already have open tracking issues.

## Investigation Process

For each failure where `needsInvestigation` is `true`:

### 1. Read Context

- Read the failure logs from the JSON entry
- Read the collector source at `BinDays.Api.Collectors/Collectors/Councils/{councilName}.cs`

### 2. Re-run the Integration Test

Council websites go down and come back, and single-origin council servers drop connections under no
particular pattern. A failure that does not reproduce is almost always upstream flakiness rather than
a collector regression, so establish this before spending time on anything else:

Run it with HTTP logging on, so the output shows every request the collector made and every response
the council sent back:

```bash
BINDAYS_ENABLE_HTTP_LOGGING=true dotnet test BinDays.Api.IntegrationTests \
  --filter "FullyQualifiedName~{councilName}Tests" --logger "console;verbosity=detailed" \
  > /tmp/{councilName}-rerun.log 2>&1
```

Replace `{councilName}` with the name from the failure entry (e.g. `BarnetCouncil`). The first run
also builds the Dart client, so allow several minutes. The output is long, so write it to a file and
search it rather than reading it whole.

Record the outcome:

- **Test passed on re-run** — the failure did not reproduce. Categorise as **Transient** and skip the
  Playwright check entirely; a passing end-to-end test is strictly stronger evidence than a manual
  browse, and there is nothing for a screenshot to show.
- **Test failed on re-run** — the failure is reproducible. Continue to step 2b, and quote the fresh
  error rather than the one from the original run, since the original logs can be stale or truncated.

### 2b. Find the Real Error and the Council's Response

Skip this step if the test passed on re-run.

**The error in `failure-context.json` is usually not the real error.** The tests call the BinDays API,
and the API calls the collector. When the collector throws, the API returns a 500, so the test fails
with:

```
System.Net.Http.HttpRequestException : Response status code does not indicate success: 500 (Internal Server Error).
   at ...IntegrationTestClient.PostToApiAsync...
```

That 500 comes from **BinDays, not from the council**. It says only that the collector threw, never
that the council website is down. Do not treat it as evidence of a council outage.

Find the collector's own exception in the re-run output. The API logs it on a line starting with
`fail: BinDays.Api.Controllers.CollectorsController`, followed by the exception type and a stack
trace that points at a line of the collector:

```bash
grep -n -A6 "fail: BinDays.Api" /tmp/{councilName}-rerun.log | head -40
```

For example: `KeyNotFoundException: The given key was not present in the dictionary` at
`{councilName}.cs:line 399`. Use this exception, with the collector line, as the **Key error** in the
issue. Read that line of the collector to see what it expected to find.

Then find the response the collector was parsing when it threw: the last response logged before the
`fail:` line (search the HTTP log for `statusCode`, `<title>` or the URL of the collector's last
request). Decide what it is:

- **A block or error page from the council's side**: a Cloudflare challenge (`<title>Just a
  moment...</title>`, `server: cloudflare`, status 403 or 503), a 403 from
  `Microsoft-Azure-Application-Gateway`, `awselb` or `nginx`, a maintenance page, or a 5xx status from
  the council. The council side is at fault: **Website down**.
- **A normal page or JSON with real data in it** (status 200, addresses or dates visible), where the
  collector threw while parsing it. A missing key, a regex that no longer matches, `Sequence contains no
  elements` or a renamed field all mean the council changed its format: **Website changed**. Say what
  changed. For example, "the JSON key `RESULTS_1.FIELD12` is now `RESULTSDEC_1.FIELD24`; dates are
  still present."
- **Empty results** (status 200 but no addresses or dates for the test address, usually
  `BinDaysNotFoundException` or `AddressesNotFoundException`): do step 2c before choosing a category.

If the collector got past a step, the council answered that step. Reaching the last request at all
means no block stopped the earlier ones.

### 2c. Empty Results: Test Address, Collector, or Council Data?

Skip this step unless step 2b found empty results.

An empty result has three possible causes, and each needs a different fix. Tell them apart before you
categorise; never assume the test address is the problem just because it has no dates.

1. **Does the council's response contain the data?** Search the last response for dates, the bin
   names or the address. If the data is there but the collector returned nothing, the collector is
   misreading it: **Collector bug**.
2. **If the council says it has nothing** (an empty list, a "No information was found" or "no
   collections" page, `rows: []`), find out whether that is true for **only the test address** or for
   **every address**. Probe about 5 other addresses, no more, because bulk lookups trip council rate
   limits:
   - 2–3 other addresses in the test postcode (different `addressIndex` values), and
   - 2 residential addresses in a **different** postcode in the council's area (for example the example
     postcode shown on the council's lookup page).

   Ignore non-residential results (schools, halls, shops, offices, post offices): they have no
   household collections even when the council is fine, so they prove nothing either way.

   Probe with a throwaway test file, then delete it. Do not edit the real test file:

   ```bash
   cat > BinDays.Api.IntegrationTests/Collectors/Councils/ZzProbeTests.cs << 'EOF'
   namespace BinDays.Api.IntegrationTests.Collectors.Councils;

   using BinDays.Api.Collectors.Collectors.Councils;
   using BinDays.Api.IntegrationTests.Helpers;
   using System.Threading.Tasks;
   using Xunit;
   using Xunit.Abstractions;

   public class ZzProbeTests(ITestOutputHelper outputHelper)
   {
   	[Theory]
   	[InlineData("{test postcode}", 3)]
   	[InlineData("{test postcode}", 8)]
   	[InlineData("{other postcode}", 0)]
   	public async Task Probe(string postcode, int addressIndex)
   	{
   		await TestSteps.EndToEnd(new IntegrationTestClient(outputHelper), postcode, new {councilName}().GovUkId, outputHelper, addressIndex);
   	}
   }
   EOF
   dotnet test BinDays.Api.IntegrationTests --filter "FullyQualifiedName~ZzProbeTests" \
     --logger "console;verbosity=detailed" > /tmp/{councilName}-probe.log 2>&1
   rm BinDays.Api.IntegrationTests/Collectors/Councils/ZzProbeTests.cs
   grep -E "Successfully retrieved .* bin days|No bin days found|No addresses found" /tmp/{councilName}-probe.log | sort -u
   ```

3. **Decide:**
   - **Other residential addresses also have no dates**, especially in a different postcode: the
     council's data is missing or being reloaded. Category **No council data**. This is a council
     issue, not a stale test address. A test that passed in the previous scheduled run and now fails
     the same way for several addresses points strongly to this.
   - **Only the test address has no dates**, while others return them: the test address is stale.
     Category **Stale test address**. Name a specific replacement that you saw return dates (postcode
     and address index, or UID).
   - **Every address fails, but the council's response contains the data**: **Collector bug** (see
     point 1).

Say in the issue body which addresses you probed and what each returned (postcode and outcome; leave
out house numbers for anything outside the test postcode).

### 3. Check the Council Website with Playwright

Skip this step entirely if the test passed on re-run.

When the failure did reproduce, use the Playwright MCP browser as supporting evidence. It's useful
when step 2b could not show what the council returned, or to confirm what a real user sees. It is
**weaker evidence than the collector's own responses from step 2b**. The collector's requests use a
real browser's TLS fingerprint, but this CI runner's Playwright browser is easily flagged by bot
protection. Cloudflare and similar services often challenge it when they let the collector through.

**A bot challenge or "verify you are human" page in Playwright does not mean the website is broken.**
If Playwright hits one, record the Website check as **Could not determine (bot challenge in
Playwright)** and categorise from step 2b.

Extract the council's base URL from the collector source (look for the first `Uri` or URL string). Then:

1. Navigate to the council's bin collection / waste services page
2. Attempt an address search using the postcode from the test logs (look for `postcode:` or similar in the logs), or try a generic local postcode if none is present
3. Check whether real addresses are returned in the results
4. Select an address and confirm that actual bin collection dates are displayed

If the website says it has no dates for the test address, select a second address (a different house in
the same postcode) before recording the outcome. A "no information" page for one address says nothing
about whether the website works for everyone else.

Record the outcome:
- **Website working** — you were able to complete a full address search and see bin day results
- **Website broken** — the page failed to load, the search returned no results, an error was shown, the page structure was unrecognisable, or no address you tried had dates

If the Playwright check cannot be completed (e.g. the URL cannot be determined), note this and fall back to log-based categorisation only.

After completing the check (regardless of outcome), take a screenshot of the final page state using the Playwright MCP `browser_take_screenshot` tool. Then save it under the council name so it can be attached to the issue:

```bash
LATEST=$(ls -t .agent/playwright/out/*.png 2>/dev/null | head -1)
[ -n "$LATEST" ] && cp "$LATEST" ".agent/playwright/out/{councilName}-website.png"
```

Replace `{councilName}` with the actual council name from the failure entry (e.g. `BarnetCouncil`).

### 4. Categorise the Failure

Use the re-run result, the collector's exception and responses from step 2b, the probes from step 2c, and the Playwright result
to determine which category fits:

- **Transient** — the test passed on re-run. The failure did not reproduce, so no code fix is needed.
  Typical causes: a brief council outage, a dropped TCP connection (`CURLcode 7` /
  `CURLE_COULDNT_CONNECT`, `Connection refused`), a one-off 5xx, or a timeout. Councils served from a
  single origin IP with no CDN produce these repeatedly.
- **Website down** — the response the collector received in step 2b is a block, error or maintenance
  page from the council's side, or the Dart client could not reach the council at all (`Dart CLI
  failed`, SSL errors, connection refused, timeouts). No code fix needed. The API's own `500 (Internal
  Server Error)` from `PostToApiAsync` is **not** evidence for this category (see step 2b).
- **Website changed** — the council answered with a normal page or JSON that still contains the data,
  but the collector threw while parsing it (`KeyNotFoundException`, `InvalidOperationException`,
  `NullReferenceException`, `FormatException`, a regex not matching). The council changed its format
  and the collector no longer matches it. Say what changed.
- **Collector bug** — `BinDaysNotFoundException` or `AddressesNotFoundException`, while the council's
  response (step 2b) or Playwright shows addresses and bin days for the same postcode. The collector is
  parsing the response incorrectly (for example a regex that no longer matches the markup).
- **Stale test address** — step 2c showed that only the test address has no dates, while other
  addresses return them. The test postcode or UID needs updating to the replacement you found.
- **No council data** — step 2c showed that the council returns no dates for other residential
  addresses too, including in another postcode. The council's own data is missing or being reloaded.
  No code fix is needed, and the test address is not the problem.

Precedence, strongest signal first:

1. **The re-run takes precedence over everything.** If the test passed, the category is **Transient**,
   no matter how the original logs read. Do not categorise a non-reproducing failure as
   "Website changed" — that label sends a human hunting for a regression that is not there.
2. **The collector's own responses from step 2b come next.** If they show the council returning real
   data that the collector failed to parse, the failure is code-side ("Website changed" or "Collector
   bug"), even if Playwright was blocked or the website looked broken in Playwright.
3. **Playwright comes last.** Use it only when step 2b could not show what the council returned. If the
   test still fails but Playwright shows the website working end-to-end, the failure is code-side.

### 4b. Decide the Verdict

Every issue must say plainly whether anything can be done in BinDays. Pick exactly one verdict:

| Category | Verdict | Meaning |
|----------|---------|---------|
| Transient | **Council issue** | Nothing to fix. The issue closes itself once a scheduled run passes. |
| Website down | **Council issue** | Nothing to fix. Wait for the council website to recover. |
| Website changed | **Action required** | Update the collector to match the council website. |
| Collector bug | **Action required** | Fix the collector's parsing. |
| Stale test address | **Action required** | Update the test to the replacement address found in step 2c. |
| No council data | **Council issue** | Nothing to fix. Wait for the council's data to return. |

If the test still fails and you could not determine whether the website works, choose **Action required**. Only call
something a council issue when you have evidence that the council side is at fault, because a council issue tells
humans they can ignore it.

### 5. Create a GitHub Issue

For every failure, create a GitHub issue with:

- **Title:** `Broken collector: {councilName}` (this exact format is required for deduplication — do not deviate)
- **Labels:** `collector broken`, plus exactly one verdict label. Do not add a category label: the category goes in
  the body's **Category** row.

  | Verdict | Label |
  |---------|-------|
  | Council issue | `council issue` |
  | Action required | `action required` |

  These labels already exist in the repository — use them exactly as written and do not create new ones.
- **Body:** use a markdown table for the key details, followed by any extra notes. The first row states the verdict
  and, for **Action required**, the specific thing to do. Use this format:

  ```markdown
  | Field | Value |
  |-------|-------|
  | Action required | {"No — council issue, nothing to fix in BinDays" / "Yes — {what to change, e.g. update the address regex in {councilName}.cs}"} |
  | Category | {category} |
  | Key error | {the collector's exception and line from step 2b, e.g. `KeyNotFoundException` at `{councilName}.cs:line 399`; the API's 500 only if no collector exception was logged} |
  | Council response | {what the collector received at the failing step, e.g. "200 JSON, dates present, key renamed" / "403 Cloudflare challenge" / "Not checked (test passed on re-run)"} |
  | Test re-run | {Passed / Failed} |
  | Website check | {Working / Broken / Could not determine (bot challenge in Playwright) / Could not determine / Skipped} |
  | Workflow run | [{runId}]({runUrl}) |

  {any additional notes, e.g. pattern across failures, what Playwright found}
  ```

Use the `gh` CLI to create issues. Write the body to a temp file and use `--body-file` to preserve newlines:

```bash
cat > /tmp/issue-body.md << 'EOF'
| Field | Value |
|-------|-------|
| Action required | {No — council issue, nothing to fix in BinDays / Yes — what to change} |
| Category | {category} |
| Key error | {collector exception and line} |
| Council response | {what the collector received at the failing step} |
| Test re-run | {Passed / Failed} |
| Website check | {Working / Broken / Could not determine (bot challenge in Playwright) / Could not determine / Skipped} |
| Workflow run | [{runId}]({runUrl}) |

{any additional notes}
EOF
gh issue create --title "Broken collector: {councilName}" --label "collector broken" --label "{verdict label}" --body-file /tmp/issue-body.md
```

The `collector broken` label is required on every issue — the pipeline check and the automatic closing of resolved issues both find issues by it.

## Important Notes

- If **all** failures are in the same category (e.g. all "Website down"), mention this pattern in the first issue body. It may indicate a runner or network problem rather than individual council issues.
- An issue is still required for every failure where `needsInvestigation` is `true`, including
  **Transient** ones — the pipeline check does not exempt them. Label them `council issue` and state
  plainly in the body that the test passed on re-run and that no code fix is needed, so a human can
  close it without re-investigating. The "Close resolved issues" job will also close it automatically once a
  scheduled run passes.
- Include the Playwright finding in the issue body (e.g. "Website manually verified as working" or "Website appears to be down"), so that humans reading the issue have the full context.
- Never base a **Council issue** verdict only on the API's `500 (Internal Server Error)` or on a bot challenge seen in Playwright. Neither shows the council is at fault. A wrong council-issue verdict tells humans to ignore a real bug, and the collector stays broken for every user.
