using System.Text.Json.Nodes;

namespace MyMinimalist.Core;

/// <summary>Rules as JSON, in the same shape the Android app uses.</summary>
public static class RuleJson
{
    public static JsonObject ToJson(Rule rule)
    {
        var o = new JsonObject
        {
            ["id"] = rule.Id,
            ["name"] = rule.Name,
            ["kind"] = rule.Kind == RuleKind.Lifetime ? "LIFETIME" : "SCHEDULE",
            ["createdAt"] = rule.CreatedAt,
            ["domains"] = new JsonArray(rule.Domains.Select(d => (JsonNode?)JsonValue.Create(d)).ToArray()),
        };
        if (rule.BlockShorts) o["shorts"] = true;
        if (rule.Channels.Count > 0)
        {
            o["channels"] = new JsonArray(rule.Channels.Select(c => (JsonNode?)JsonValue.Create(c)).ToArray());
        }
        if (rule.Schedule is { } s)
        {
            o["schedule"] = new JsonObject
            {
                ["days"] = new JsonArray(s.Days.Select(d => (JsonNode?)JsonValue.Create(d)).ToArray()),
                ["start"] = s.StartMinute,
                ["end"] = s.EndMinute,
            };
        }
        return o;
    }

    public static JsonArray ToJson(IEnumerable<Rule> rules) =>
        new(rules.Select(r => (JsonNode?)ToJson(r)).ToArray());

    /// <exception cref="FormatException">The JSON doesn't describe a valid rule.</exception>
    public static Rule FromJson(JsonNode? node)
    {
        try
        {
            var o = node?.AsObject() ?? throw new FormatException("Rule missing.");
            var kind = (string?)o["kind"] switch
            {
                "LIFETIME" => RuleKind.Lifetime,
                "SCHEDULE" => RuleKind.Schedule,
                var other => throw new FormatException($"Unknown rule kind '{other}'."),
            };
            Schedule? schedule = null;
            if (o["schedule"] is JsonObject s)
            {
                schedule = new Schedule(
                    s["days"]?.AsArray().Select(d => (int)d!) ?? [],
                    (int)s["start"]!,
                    (int)s["end"]!);
            }
            return new Rule(
                id: (string?)o["id"] ?? throw new FormatException("Rule id missing."),
                name: (string?)o["name"] ?? "",
                kind: kind,
                schedule: schedule,
                domains: o["domains"]?.AsArray().Select(d => (string?)d ?? throw new FormatException("Bad domain.")) ?? [],
                createdAt: (long?)o["createdAt"] ?? 0,
                channels: o["channels"]?.AsArray().Select(c => (string?)c ?? throw new FormatException("Bad channel.")),
                blockShorts: (bool?)o["shorts"] ?? false);
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or NullReferenceException or InvalidCastException)
        {
            throw new FormatException("Not a valid rule: " + e.Message, e);
        }
    }

    public static List<Rule> ListFromJson(JsonNode? node) =>
        node is null ? [] : node.AsArray().Select(FromJson).ToList();

    public static string Encode(IEnumerable<Rule> rules) => ToJson(rules).ToJsonString();

    public static List<Rule> Decode(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : ListFromJson(JsonNode.Parse(json));
}
