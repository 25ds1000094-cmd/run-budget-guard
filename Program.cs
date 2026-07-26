using System.Text.Json;

var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();


app.MapPost("/run-guard", (RunRequest request) =>
{
    int totalTokens = request.Steps.Sum(x => x.TokensUsed);


    // -----------------------------
    // Budget check
    // -----------------------------

    if (totalTokens >= request.BudgetTokens)
    {
        return Results.Json(new
        {
            decision = "halt",
            reason = $"Cumulative tokens_used ({totalTokens}) has reached the budget ({request.BudgetTokens})."
        });
    }



    // -----------------------------
    // Prepare canonical calls
    // -----------------------------

    var calls = request.Steps
        .Select(step => new ToolCall
        {
            Tool = step.Tool,
            Args = Canonicalize(step.Args)
        })
        .ToList();



    // -----------------------------
    // Loop checks
    // -----------------------------

    if (HasThreeIdenticalCalls(calls))
    {
        return Results.Json(new
        {
            decision = "halt",
            reason = "Detected three or more identical tool calls in a row."
        });
    }



    if (HasABCycle(calls))
    {
        return Results.Json(new
        {
            decision = "halt",
            reason = "Detected repeating A-B-A-B-A-B tool call cycle."
        });
    }



    return Results.Json(new
    {
        decision = "continue",
        reason = "Under budget; no repeated loop detected."
    });

});



app.Run();





// =====================================================
// LOOP DETECTION
// =====================================================


static bool HasThreeIdenticalCalls(List<ToolCall> calls)
{
    if (calls.Count < 3)
        return false;


    int count = 1;


    for (int i = calls.Count - 2; i >= 0; i--)
    {
        if (SameCall(calls[i], calls[^1]))
        {
            count++;
        }
        else
        {
            break;
        }
    }


    return count >= 3;
}




static bool HasABCycle(List<ToolCall> calls)
{
    if (calls.Count < 6)
        return false;


    int start = calls.Count - 6;


    var a = calls[start];
    var b = calls[start + 1];


    // A and B cannot be the same call
    // otherwise it is handled by the 3-repeat detector
    if (SameCall(a, b))
        return false;



    for (int i = 0; i < 6; i++)
    {
        var expected = (i % 2 == 0) ? a : b;


        if (!SameCall(calls[start + i], expected))
        {
            return false;
        }
    }


    return true;
}





static bool SameCall(ToolCall a, ToolCall b)
{
    return a.Tool == b.Tool &&
           a.Args == b.Args;
}





// =====================================================
// JSON CANONICALIZATION
// =====================================================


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

                // remove tracing id
                .Where(p => p.Name != "request_id")

                // sort keys
                .OrderBy(p => p.Name)

                .Select(p =>
                    $"\"{p.Name}\":{CleanJson(p.Value)}");


            return "{" +
                   string.Join(",", properties) +
                   "}";




        case JsonValueKind.Array:

            return "[" +
                   string.Join(",",
                       element
                       .EnumerateArray()
                       .Select(CleanJson))
                   +
                   "]";




        case JsonValueKind.String:


            string value = element
                .GetString()?
                .Trim()
                .Replace(" ", "")
                .Replace("\t", "")
                .Replace("\n", "")
                ?? "";


            return JsonSerializer.Serialize(value);




        default:

            return element.ToString();
    }
}





// =====================================================
// DATA MODELS
// =====================================================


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
