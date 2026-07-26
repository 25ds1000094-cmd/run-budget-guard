using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;


var builder = WebApplication.CreateBuilder(args);

builder.WebHost.UseUrls("http://0.0.0.0:8080");


var app = builder.Build();



app.MapPost("/run-guard", (RunRequest request) =>
{
    request.Steps ??= new List<Step>();


    // --------------------------------
    // Budget calculation
    // --------------------------------

    int totalTokens = request.Steps
        .Sum(s => s.TokensUsed);



    if (totalTokens >= request.BudgetTokens)
    {
        return Results.Json(new
        {
            decision = "halt",
            reason =
            $"Cumulative tokens_used ({totalTokens}) has reached the budget ({request.BudgetTokens})."
        });
    }



    // --------------------------------
    // Canonical tool calls
    // --------------------------------

    var calls = request.Steps
        .Select(s => new CallInfo
        {
            Tool = s.Tool ?? "",
            Args = CanonicalJson(s.Args)
        })
        .ToList();



    // --------------------------------
    // Loop detection
    // --------------------------------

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
            reason = "Detected repeating A-B tool cycle."
        });
    }



    return Results.Json(new
    {
        decision = "continue",
        reason = "Under budget and no loop detected."
    });

});



app.Run();





// ======================================================
// LOOP DETECTION
// ======================================================


static bool HasThreeIdenticalCalls(List<CallInfo> calls)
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





static bool HasABCycle(List<CallInfo> calls)
{
    if (calls.Count < 6)
        return false;


    int start = calls.Count - 6;


    var a = calls[start];
    var b = calls[start + 1];



    // Same call is handled by 3-repeat logic
    if (SameCall(a, b))
        return false;



    for (int i = 0; i < 6; i++)
    {
        var expected = (i % 2 == 0)
            ? a
            : b;


        if (!SameCall(calls[start + i], expected))
        {
            return false;
        }
    }


    return true;
}





static bool SameCall(CallInfo a, CallInfo b)
{
    return a.Tool == b.Tool
        && a.Args == b.Args;
}






// ======================================================
// JSON CANONICALIZATION
// ======================================================


static string CanonicalJson(JsonElement element)
{
    return Normalize(element);
}



static string Normalize(JsonElement element)
{
    switch(element.ValueKind)
    {

        case JsonValueKind.Object:

            var properties =
                element
                .EnumerateObject()

                // remove tracing id
                .Where(p =>
                    p.Name != "request_id")

                // stable ordering
                .OrderBy(p =>
                    p.Name)

                .Select(p =>
                    "\"" +
                    p.Name +
                    "\":" +
                    Normalize(p.Value));


            return "{"
                + string.Join(",", properties)
                + "}";



        case JsonValueKind.Array:

            return "["
                + string.Join(",",
                    element
                    .EnumerateArray()
                    .Select(Normalize))
                + "]";



        case JsonValueKind.String:

            string value =
                element.GetString() ?? "";


            // Ignore whitespace-only differences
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






// ======================================================
// DATA MODELS
// ======================================================


public class RunRequest
{

    [JsonPropertyName("budget_tokens")]
    public int BudgetTokens { get; set; }



    [JsonPropertyName("steps")]
    public List<Step> Steps { get; set; }
        = new();

}




public class Step
{

    [JsonPropertyName("step_number")]
    public int StepNumber { get; set; }



    [JsonPropertyName("tool")]
    public string Tool { get; set; }
        = "";



    [JsonPropertyName("args")]
    public JsonElement Args { get; set; }



    [JsonPropertyName("tokens_used")]
    public int TokensUsed { get; set; }

}




public class CallInfo
{

    public string Tool { get; set; }
        = "";


    public string Args { get; set; }
        = "";

}
