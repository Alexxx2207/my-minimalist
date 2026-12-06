using System;
using System.IO.Pipes;
using System.Text.Json.Nodes;
using System.Threading;
using MyMinimalist.Core;

namespace MyMinimalist.Ipc;

/// <summary>Asks the service something. Every call returns null if the service can't be reached.</summary>
internal static class ServiceClient
{
    public static JsonObject? Call(JsonObject request, int timeoutMs = 4000)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", AppInfo.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            pipe.Connect(timeoutMs);
            using var cancel = new CancellationTokenSource(timeoutMs);
            PipeIo.WriteLineAsync(pipe, request.ToJsonString(), cancel.Token).GetAwaiter().GetResult();
            var line = PipeIo.ReadLineAsync(pipe, cancel.Token).GetAwaiter().GetResult();
            return line is null ? null : JsonNode.Parse(line) as JsonObject;
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static ServiceState? State()
    {
        var reply = Call(new JsonObject { ["op"] = "state" });
        return reply is null ? null : ServiceState.Parse(reply);
    }

    /// <summary>"saved", "empty", "locked", "invalid", or null if the service didn't answer.</summary>
    public static string? Save(Rule rule) =>
        (string?)Call(new JsonObject { ["op"] = "save", ["rule"] = RuleJson.ToJson(rule) })?["result"];

    /// <summary>"deleted", "locked", "notfound", or null if the service didn't answer.</summary>
    public static string? Delete(string id) =>
        (string?)Call(new JsonObject { ["op"] = "delete", ["id"] = id })?["result"];
}
