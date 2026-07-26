using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();


app.MapPost("/run-guard", (RunRequest request) =>
{
    int totalTokens = request.Steps.Sum(x => x.TokensUsed);


    // Budget check
    if (totalTokens >= request.BudgetTokens)
    {
        return Results.Json(new
        {
            decision = "halt",
            reason =
            $"Cumulative tokens_used ({totalTokens}) has reached the budget ({request.BudgetTokens})."
        });
    }


    var calls = request.Steps
        .Select(step => new ToolCall
        {
            Tool = step.Tool,
            Args = Canonicalize(step.Args)
        })
        .ToList();



    // Three identical calls in a row
    if (HasThreeIdenticalCalls(calls))
    {
        return Results.Json(new
        {
            decision = "halt",
            reason = "Detected three identical tool calls in a row."
        });
    }



    // A-B-A-B-A-B cycle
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




// ---------------- MODELS ----------------


record RunRequest
{
    public int BudgetTokens { get; set; }
    public List<Step> Steps { get; set; } = new();
}


record Step
{
    public int StepNumber { get; set; }
    public string Tool { get; set; } = "";
    public JsonElement Args { get; set; }
    public int TokensUsed { get; set; }
}


class ToolCall
{
    public string Tool { get; set; } = "";
    public string Args { get; set; } = "";
}




// ---------------- LOOP DETECTION ----------------


static bool HasThreeIdenticalCalls(List<ToolCall> calls)
{
    if (calls.Count < 3)
        return false;


    for(int i = calls.Count - 3; i < calls.Count; i++)
    {
        if (calls[i].Tool != calls[^1].Tool ||
            calls[i].Args != calls[^1].Args)
        {
            return false;
        }
    }

    return true;
}



static bool HasABCycle(List<ToolCall> calls)
{
    if (calls.Count < 6)
        return false;


    int n = calls.Count;


    var a = calls[n-6];
    var b = calls[n-5];


    for(int i = n-6; i < n; i++)
    {
        var expected = ((i-(n-6)) % 2 == 0) ? a : b;

        if(calls[i].Tool != expected.Tool ||
           calls[i].Args != expected.Args)
        {
            return false;
        }
    }


    return true;
}



// ---------------- JSON CLEANING ----------------


static string Canonicalize(JsonElement element)
{
    return CleanJson(element);
}



static string CleanJson(JsonElement element)
{
    switch(element.ValueKind)
    {

        case JsonValueKind.Object:

            var properties =
                element.EnumerateObject()
                .Where(p => p.Name != "request_id")
                .OrderBy(p => p.Name)
                .Select(p =>
                    $"\"{p.Name}\":{CleanJson(p.Value)}");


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
