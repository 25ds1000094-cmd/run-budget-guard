using System.Text.Json;
using System.Text.RegularExpressions;


var builder = WebApplication.CreateBuilder(args);

// Render compatibility
builder.WebHost.UseUrls("http://0.0.0.0:8080");


var app = builder.Build();



app.MapPost("/run-guard", (RunRequest request) =>
{
    int totalTokens = request.Steps.Sum(s => s.TokensUsed);



    // -----------------------------
    // Budget rule
    // -----------------------------

    if (totalTokens >= request.BudgetTokens)
    {
        return Results.Json(new
        {
            decision = "halt",
            reason =
                $"Cumulative tokens_used ({totalTokens}) has reached the budget ({request.BudgetTokens})."
        });
    }



    // -----------------------------
    // Canonicalize calls
    // -----------------------------

    List<ToolCall> calls = request.Steps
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
            reason = "Detected three identical tool calls in a row."
        });
    }



    if (HasTwoStepCycle(calls))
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
        reason = "Under budget and no loop detected."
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


    int last = calls.Count - 1;


    return SameCall(calls[last], calls[last - 1])
        && SameCall(calls[last], calls[last - 2]);
}





static bool HasTwoStepCycle(List<ToolCall> calls)
{
    if (calls.Count < 6)
        return false;


    int start = calls.Count - 6;


    ToolCall a = calls[start];
    ToolCall b = calls[start + 1];



    // If A and B are the same,
    // the repeat detector handles it.
    if (SameCall(a, b))
        return false;



    for (int i = 0; i < 6; i++)
    {
        ToolCall expected =
            (i % 2 == 0) ? a : b;


        if (!SameCall(calls[start + i], expected))
        {
            return false;
        }
    }


    return true;
}





static bool SameCall(ToolCall a, ToolCall b)
{
    return a.Tool == b.Tool
        && a.Args == b.Args;
}





// =====================================================
// JSON CANONICALIZATION
// =====================================================


static string Canonicalize(JsonElement element)
{
    return NormalizeJson(element);
}



static string NormalizeJson(JsonElement element)
{
    switch (element.ValueKind)
    {

        case JsonValueKind.Object:

            return "{"
                +
                string.Join(",",
                    element
                    .EnumerateObject()

                    // remove tracing field
                    .Where(p => p.Name != "request_id")

                    // stable ordering
                    .OrderBy(p => p.Name)

                    .Select(p =>
                        "\"" +
                        p.Name +
                        "\":" +
                        NormalizeJson(p.Value)
                    )
                )
                +
                "}";



        case JsonValueKind.Array:

            return "["
                +
                string.Join(",",
                    element
                    .EnumerateArray()
                    .Select(NormalizeJson)
                )
                +
                "]";



        case JsonValueKind.String:

            string value =
                element.GetString() ?? "";


            // Remove only formatting whitespace differences.
            // Keep meaningful spaces.
            value = Regex.Replace(
                value,
                @"\s+",
                " "
            )
            .Trim();



            return JsonSerializer.Serialize(value);



        default:

            return element.ToString();
    }
}





// =====================================================
// MODELS
// =====================================================


public class RunRequest
{
    public int BudgetTokens { get; set; }

    public List<Step> Steps { get; set; }
        = new();
}




public class Step
{
    public int StepNumber { get; set; }

    public string Tool { get; set; }
        = "";

    public JsonElement Args { get; set; }

    public int TokensUsed { get; set; }
}




public class ToolCall
{
    public string Tool { get; set; }
        = "";

    public string Args { get; set; }
        = "";
}
