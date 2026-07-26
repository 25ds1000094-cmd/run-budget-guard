using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();


app.MapPost("/run-guard", (RunRequest request) =>
{
    int totalTokens = request.Steps.Sum(x => x.TokensUsed);


    if (totalTokens >= request.BudgetTokens)
    {
        return Results.Json(new
        {
            decision = "halt",
            reason = $"Cumulative tokens_used ({totalTokens}) has reached the budget ({request.BudgetTokens})."
        });
    }


    var calls = request.Steps
        .Select(step => new ToolCall
        {
            Tool = step.Tool,
            Args = Canonicalize(step.Args)
        })
        .ToList();


    if (HasThreeIdenticalCalls(calls))
    {
        return Results.Json(new
        {
            decision = "halt",
            reason = "Detected three identical tool calls in a row."
        });
    }


    if (HasABCycle(calls))
    {
        return Results.Json(new
        {
            decision = "halt",
            reason = "Detected repeating A-B tool call cycle."
        });
    }


    return Results.Json(new
    {
        decision = "continue",
        reason = "Well under budget; no loop detected."
    });
});


app.Run();



// ---------------- FUNCTIONS ----------------


static bool HasThreeIdenticalCalls(List<ToolCall> calls)
{
    if (calls.Count < 3)
        return false;


    int start = calls.Count - 3;


    return calls[start].Tool == calls[start + 1].Tool &&
           calls[start].Tool == calls[start + 2].Tool &&
           calls[start].Args == calls[start + 1].Args &&
           calls[start].Args == calls[start + 2].Args;
}



static bool HasABCycle(List<ToolCall> calls)
{
    if (calls.Count < 6)
        return false;


    int n = calls.Count;


    for (int i = n - 6; i < n; i++)
    {
        var expected = ((i - (n - 6)) % 2 == 0)
            ? calls[n - 6]
            : calls[n - 5];


        if (calls[i].Tool != expected.Tool ||
            calls[i].Args != expected.Args)
        {
            return false;
        }
    }


    return true;
}



static string Canonicalize(JsonElement element)
{
    return CleanJson(element);
}



static string CleanJson(JsonElement element)
{
    switch (element.ValueKind)
    {
        case JsonValueKind.Object:

            var properties = element
                .EnumerateObject()
                .Where(x => x.Name != "request_id")
                .OrderBy(x => x.Name)
                .Select(x =>
                    $"\"{x.Name}\":{CleanJson(x.Value)}");


            return "{" + string.Join(",", properties) + "}";


        case JsonValueKind.Array:

            return "[" +
                   string.Join(",",
                       element.EnumerateArray()
                       .Select(CleanJson))
                   + "]";


        case JsonValueKind.String:

            return JsonSerializer.Serialize(
                element.GetString()?.Trim());


        default:

            return element.ToString();
    }
}



// ---------------- MODELS ----------------


public class RunRequest
{
    public int BudgetTokens { get; set; }

    public List<Step> Steps { get; set; } = new();
}



public class Step
{
    public int StepNumber { get; set; }

    public string Tool { get; set; } = "";

    public JsonElement Args { get; set; }

    public int TokensUsed { get; set; }
}



public class ToolCall
{
    public string Tool { get; set; } = "";

    public string Args { get; set; } = "";
}
