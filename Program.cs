using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;


var builder = WebApplication.CreateBuilder(args);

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

    var calls = request.Steps
        .Select(s => new CallInfo
        {
            Tool = s.Tool,
            Args = CanonicalJson(s.Args)
        })
        .ToList();



    // -----------------------------
    // Loop rule 1:
    // same call 3+ times consecutively
    // -----------------------------

    if (ThreeSameCalls(calls))
    {
        return Results.Json(new
        {
            decision = "halt",
            reason = "Detected three identical tool calls in a row."
        });
    }




    // -----------------------------
    // Loop rule 2:
    // A,B,A,B,A,B
    // -----------------------------

    if (ABABAB(calls))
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





// =================================================
// LOOP DETECTION
// =================================================


static bool ThreeSameCalls(List<CallInfo> calls)
{
    if (calls.Count < 3)
        return false;


    int n = calls.Count;


    return Same(calls[n - 1], calls[n - 2])
        && Same(calls[n - 2], calls[n - 3]);
}




static bool ABABAB(List<CallInfo> calls)
{
    if (calls.Count < 6)
        return false;


    int n = calls.Count;


    var a = calls[n - 6];
    var b = calls[n - 5];


    // Same pattern handled above
    if (Same(a, b))
        return false;



    for (int i = 0; i < 6; i++)
    {
        var expected = (i % 2 == 0) ? a : b;

        if (!Same(calls[n - 6 + i], expected))
            return false;
    }


    return true;
}




static bool Same(CallInfo a, CallInfo b)
{
    return a.Tool == b.Tool
        && a.Args == b.Args;
}





// =================================================
// JSON CANONICALIZATION
// =================================================


static string CanonicalJson(JsonElement element)
{
    return Normalize(element);
}



static string Normalize(JsonElement element)
{

    switch(element.ValueKind)
    {


        case JsonValueKind.Object:

            var props =
                element
                .EnumerateObject()

                // remove tracing id
                .Where(p =>
                    p.Name != "request_id")

                // sort keys
                .OrderBy(p =>
                    p.Name)

                .Select(p =>
                    "\"" +
                    p.Name +
                    "\":" +
                    Normalize(p.Value));


            return "{" +
                   string.Join(",", props) +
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


            string value =
                element.GetString() ?? "";


            // whitespace-only differences ignored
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





// =================================================
// MODELS
// =================================================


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
