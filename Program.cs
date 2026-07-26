using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();


app.MapPost("/run-guard", (RunRequest request) =>
{
    int totalTokens = request.Steps.Sum(x => x.TokensUsed);


    // Budget rule
    if (totalTokens >= request.BudgetTokens)
    {
        return Results.Json(new
        {
            decision = "halt",
            reason = $"Cumulative tokens_used ({totalTokens}) has reached the budget ({request.BudgetTokens})."
        });
    }


    var calls = request.Steps
        .Select(x => new ToolCall
        {
            Tool = x.Tool,
            Args = Canonicalize(x.Args)
        })
        .ToList();



    if (HasThreeRepeatLoop(calls))
    {
        return Results.Json(new
        {
            decision = "halt",
            reason = "Three identical tool calls repeated consecutively."
        });
    }



    if (HasAlternatingCycle(calls))
    {
        return Results.Json(new
        {
            decision = "halt",
            reason = "Detected repeating two-step tool call cycle."
        });
    }



    return Results.Json(new
    {
        decision = "continue",
        reason = "Run is under budget and no loop was detected."
    });
});



app.Run();




// ==========================
// LOOP CHECKS
// ==========================


static bool HasThreeRepeatLoop(List<ToolCall> calls)
{
    if (calls.Count < 3)
        return false;


    int last = calls.Count - 1;


    return SameCall(calls[last], calls[last - 1]) &&
           SameCall(calls[last], calls[last - 2]);
}



static bool HasAlternatingCycle(List<ToolCall> calls)
{
    if (calls.Count < 6)
        return false;


    int n = calls.Count;


    var a = calls[n - 6];
    var b = calls[n - 5];


    // Same call handled separately
    if (SameCall(a, b))
        return false;



    for (int i = 0; i < 6; i++)
    {
        var expected = (i % 2 == 0) ? a : b;


        if (!SameCall(calls[n - 6 + i], expected))
            return false;
    }


    return true;
}



static bool SameCall(ToolCall a, ToolCall b)
{
    return a.Tool == b.Tool &&
           a.Args == b.Args;
}





// ==========================
// JSON NORMALIZATION
// ==========================


static string Canonicalize(JsonElement element)
{
    return Normalize(element);
}



static string Normalize(JsonElement element)
{
    switch(element.ValueKind)
    {

        case JsonValueKind.Object:

            return "{" +
                string.Join(",",
                    element
                    .EnumerateObject()

                    .Where(x => x.Name != "request_id")

                    .OrderBy(x => x.Name)

                    .Select(x =>
                        "\"" + x.Name +
                        "\":" +
                        Normalize(x.Value)))
                +
                "}";



        case JsonValueKind.Array:

            return "[" +
                string.Join(",",
                    element
                    .EnumerateArray()
                    .Select(Normalize))
                +
                "]";



        case JsonValueKind.String:

            return JsonSerializer.Serialize(
                element
                .GetString()?
                .Trim()
                .Replace("\n", " ")
                .Replace("\t", " ")
                .Replace("  ", " ")
            );



        default:

            return element.ToString();
    }
}





// ==========================
// MODELS
// ==========================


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
