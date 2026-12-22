// Runs the whole path with a scripted client: no key, no cost, no network.
// It checks our code, not the quality of a model's answers.
using System.Text.Json;
using BikeShop.Reporting;
using Microsoft.Extensions.AI;

var output = Path.Combine(AppContext.BaseDirectory, "output");
if (Directory.Exists(output))
{
    Directory.Delete(output, true);
}
Directory.CreateDirectory(output);
var log = new QuestionLog(Path.Combine(output, "questions.jsonl"));
var sales = ShopData.Sales();
var failures = 0;

void Check(string name, bool passed, string? detail = null)
{
    failures += passed ? 0 : 1;
    Console.WriteLine($"{(passed ? "ok  " : "FAIL")} {name}{(passed || detail is null ? "" : $": {detail}")}");
}

async Task<(ReadyReport? Shown, List<ChatMessage> Seen, string Text)> Ask(string question, bool streaming, params Func<string?, AIContent>[] steps)
{
    ReadyReport? shown = null;
    List<ChatMessage> seen = [];
    var step = 0;
    var model = new ScriptedChatClient((messages, options) =>
    {
        seen = [new ChatMessage(ChatRole.System, options?.Instructions), .. messages];
        return steps[step++](ScriptedChatClient.LastToolResult(messages));
    });
    var session = new ReportSession(ShopData.Catalog(), model, log, r => { shown = r; return Task.CompletedTask; });
    var text = streaming
        ? (await session.Client.GetStreamingResponseAsync(question).ToChatResponseAsync()).Text
        : (await session.Client.GetResponseAsync(question)).Text;
    return (shown, seen, text);
}

static AIContent Show(ReportDefinition definition) => ScriptedChatClient.Call("show_report", new { definition });

// The model sends JSON, so a definition written as raw JSON is the closest thing to the real case.
static AIContent ShowJson(string json) => ScriptedChatClient.Call("show_report", new { definition = JsonDocument.Parse(json).RootElement });

// 1. Grouped report, streaming.
var grouped = new ReportDefinition
{
    Title = "Bike sales by shop and category, 2026",
    Source = "Sales",
    Filters = [new() { Field = "Category", Operator = FilterOperator.NotEqual, Values = ["Accessories"] },
               new() { Field = "Date", Operator = FilterOperator.Between, Values = ["2026-01-01", "2026-06-30"] }],
    GroupBy = ["Shop", "Category"],
    Columns = [new() { Field = "Date" }, new() { Field = "Product" }, new() { Field = "Quantity", Total = Total.Sum }, new() { Field = "Amount", Total = Total.Sum }],
    SortBy = [new() { Field = "Date" }],
};
var expected = sales.Where(s => s.Category != "Accessories" && s.Date < new DateTime(2026, 7, 1)).ToList();
var run = await Ask("Bike sales by shop and category in the first half of 2026", true, _ => Show(grouped), r => new TextContent(r));
Check("grouped report: rows", run.Shown?.Rows == expected.Count, $"{run.Shown?.Rows} instead of {expected.Count}");
Check("grouped report: grand total", Text(run.Shown!, "grouped").Contains($"{expected.Sum(s => s.Amount):n2}"));
Check("the prompt describes the catalog", run.Seen[0].Text.Contains("Amount (Number)"));
Check("the prompt does not reveal unpublished fields", !run.Seen[0].Text.Contains("PurchaseCost"));
Check("no customer name reaches the model", !Transcript(run.Seen).Contains("Ada Brook"));

// 2. Summary, not streaming, from raw JSON.
run = await Ask("Revenue per product", false, _ => ShowJson("""
    {"Title":"Revenue per product","Source":"sales","GroupBy":["Product"],"SummaryOnly":true,
     "Columns":[{"Field":"Quantity","Total":"Sum"},{"Field":"Amount","Header":"Revenue","Total":"Sum"},{"Field":"Date","Header":"Sales","Total":"Count"}]}
    """), r => new TextContent(r));
Check("summary: grand total", run.Shown is not null && Text(run.Shown, "summary").Contains($"{sales.Sum(s => s.Amount):n2}"), run.Text);

// 3. Wrong definition, then corrected: the model reads the errors.
string? errors = null;
var wrong = new ReportDefinition
{
    Title = "Wrong", Source = "Sales", SummaryOnly = true,
    Columns = [new() { Field = "Price", Total = Total.Sum }, new() { Field = "Customer", Total = Total.Average }],
    Filters = [new() { Field = "Date", Operator = FilterOperator.Greater, Values = ["last month"] }],
};
run = await Ask("Sales, please", true, _ => Show(wrong), r => { errors = r; return Show(grouped); }, r => new TextContent(r));
Check("wrong definition: every error reported", errors is not null && errors.Contains("'Price' does not exist") && errors.Contains("Average needs a numeric")
    && errors.Contains("SummaryOnly needs") && errors.Contains("'last month'"), errors);
Check("wrong definition: corrected report shown", run.Shown?.Definition.Title == grouped.Title);

// 4. A value outside an enumeration fails before the validator: the model must still learn why.
string? invalid = null;
run = await Ask("Median amount", true, _ => ShowJson("""{"Title":"x","Source":"Sales","Columns":[{"Field":"Amount","Total":"Median"}]}"""),
    r => { invalid = r; return new TextContent("Sorry."); });
Check("unknown enum value: nothing shown, the model is told why", run.Shown is null && invalid?.Contains("Total") == true, invalid);

// 5. Values: shared only where the catalog says so.
string? shops = null, customers = null;
await Ask("Which shops are there?", true,
    _ => ScriptedChatClient.Call("get_field_values", new { source = "Sales", field = "Shop" }),
    r => { shops = r; return ScriptedChatClient.Call("get_field_values", new { source = "Sales", field = "Customer" }); },
    r => { customers = r; return new TextContent("Three."); });
Check("shared values", shops == "Old Town; Riverside; Station", shops);
Check("private values", customers?.Contains("private") == true && !customers.Contains("Brook"), customers);

// 6. Missing data.
await Ask("Sales by colour of the frame", true,
    _ => ScriptedChatClient.Call("report_missing_data", new { data = "frame colour", userWording = "colour of the frame" }), _ => new TextContent("Not available."));

// 7. The service fails.
var thrown = false;
try
{
    await Ask("Anything", true, _ => throw new HttpRequestException("429 Too many requests"));
}
catch (HttpRequestException)
{
    thrown = true;
}
Check("service error reaches the caller", thrown);

// 8. Saved report: same result, no model.
ReadyReport? reopened = null;
var offline = new ReportSession(ShopData.Catalog(), new ScriptedChatClient((_, _) => throw new InvalidOperationException("The model was called.")), log,
    r => { reopened = r; return Task.CompletedTask; });
await offline.OpenAsync(ReportDefinition.FromJson(grouped.ToJson()));
Check("saved report: same rows without the model", reopened?.Rows == expected.Count);
grouped.Columns[0].Field = "RemovedField";
try
{
    await offline.OpenAsync(grouped);
    Check("saved report with a removed field: refused", false);
}
catch (InvalidDataException)
{
    Check("saved report with a removed field: refused", true);
}

// 9. Edge cases of the builder.
foreach (var (name, definition) in new (string, ReportDefinition)[]
{
    ("empty", new() { Title = "No rows", Source = "Sales", Columns = [new() { Field = "Product" }], Filters = [new() { Field = "Product", Values = ["Nothing"] }] }),
    ("totals-first", new() { Title = "Total in the first column", Source = "Repairs", GroupBy = ["Returned"], Columns = [new() { Field = "Hours", Total = Total.Average }, new() { Field = "Warranty" }] }),
    ("open-repairs", new() { Title = "Bicycles still in the workshop", Source = "Repairs", Columns = [new() { Field = "Received" }, new() { Field = "Mechanic" }], Filters = [new() { Field = "Returned", Operator = FilterOperator.IsEmpty }] }),
})
{
    ReadyReport? ready = null;
    await new ReportSession(ShopData.Catalog(), new ScriptedChatClient((_, _) => throw new InvalidOperationException()), log, r => { ready = r; return Task.CompletedTask; }).OpenAsync(definition);
    Text(ready!, name);
    Check($"builder: {name}", ready!.Report.Pages.Count > 0 && (name != "open-repairs" || ready.Rows == ShopData.Repairs().Count(r => r.Returned is null)));
}

ReadyReport? ranked = null;
var ranking = new ReportDefinition { Title = "Best sellers", Source = "Sales", GroupBy = ["Product"], SummaryOnly = true,
    Columns = [new() { Field = "Amount", Total = Total.Sum }], SortBy = [new() { Field = "Amount", Descending = true }] };
await new ReportSession(ShopData.Catalog(), new ScriptedChatClient((_, _) => throw new InvalidOperationException()), log, r => { ranked = r; return Task.CompletedTask; }).OpenAsync(ranking);
var printed = Text(ranked!, "ranking");
var positions = sales.GroupBy(s => s.Product).OrderByDescending(g => g.Sum(s => s.Amount)).Select(g => printed.IndexOf(g.Key, StringComparison.Ordinal)).ToList();
Check("ranking: groups in order of their total", positions[0] > 0 && positions.SequenceEqual(positions.Order()), string.Join(" ", positions));
ranking.SortBy[0].Field = "Customer";
Check("ranking: an order that cannot be followed is refused", DefinitionValidator.Validate(ranking, ShopData.Catalog().Find("Sales")!).Any(e => e.StartsWith("SortBy")));

// 10. The log.
var entries = log.Read();
Check("log: outcomes", string.Join(" ", entries.Select(e => e.Outcome)) == "ReportShown ReportShown ReportShown Failed Answered MissingData Failed", string.Join(" ", entries.Select(e => e.Outcome)));
Check("log: tokens of every round trip, streaming", entries[2].InputTokens == 3000 && entries[2].OutputTokens == 300, $"{entries[2].InputTokens}");
Check("log: tokens, not streaming", entries[1].InputTokens == 2000, $"{entries[1].InputTokens}");
Check("log: missing data keeps the user's words", entries[5].UserWording == "colour of the frame");

Console.WriteLine($"\n{(failures == 0 ? "All checks passed" : $"{failures} checks failed")}. PDF files and log: {output}");
return failures == 0 ? 0 : 1;

static string Transcript(IEnumerable<ChatMessage> messages) =>
    string.Join("\n", messages.SelectMany(m => m.Contents).Select(c => c is FunctionResultContent f ? f.Result?.ToString() : c.ToString()));

string Text(ReadyReport ready, string file)
{
    ready.Report.CreateDocument();
    ready.Report.ExportToPdf(Path.Combine(output, file + ".pdf"));
    ready.Report.ExportToImage(Path.Combine(output, file + ".png"));
    using var stream = new MemoryStream();
    ready.Report.ExportToText(stream);
    return System.Text.Encoding.UTF8.GetString(stream.ToArray());
}
