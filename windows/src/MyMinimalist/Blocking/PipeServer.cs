using System;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MyMinimalist.Ipc;

namespace MyMinimalist.Blocking;

/// <summary>
/// Answers the window and tray agent. Any signed-in user may connect: asking for the state and adding rules is harmless,
/// and every change is checked against the locks by <see cref="Guard"/>.
/// </summary>
internal sealed class PipeServer : IDisposable
{
    private readonly Func<JsonObject, JsonObject> handle;
    private readonly CancellationTokenSource stop = new();

    public PipeServer(Func<JsonObject, JsonObject> handle) => this.handle = handle;

    public void Start() => Task.Run(AcceptLoop);

    public void Dispose() => stop.Cancel();

    private async Task AcceptLoop()
    {
        while (!stop.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = NamedPipeServerStreamAcl.Create(
                    AppInfo.PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous,
                    0, // in buffer: default
                    0, // out buffer: default
                    Security());
                await pipe.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
                var connected = pipe;
                pipe = null;
                _ = Task.Run(() => Serve(connected));
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e)
            {
                Log.Warn("Pipe: " + e.Message);
                await Task.Delay(1000).ConfigureAwait(false);
            }
            finally
            {
                pipe?.Dispose();
            }
        }
    }

    private async Task Serve(NamedPipeServerStream pipe)
    {
        using (pipe)
        using (var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10)))
        {
            try
            {
                var line = await PipeIo.ReadLineAsync(pipe, timeout.Token).ConfigureAwait(false);
                JsonObject reply;
                try
                {
                    reply = JsonNode.Parse(line ?? "") is JsonObject request
                        ? handle(request)
                        : new JsonObject { ["ok"] = false, ["error"] = "bad request" };
                }
                catch (Exception e)
                {
                    Log.Warn("Request failed: " + e.Message);
                    reply = new JsonObject { ["ok"] = false, ["error"] = "bad request" };
                }
                await PipeIo.WriteLineAsync(pipe, reply.ToJsonString(), timeout.Token).ConfigureAwait(false);
                pipe.WaitForPipeDrain();
            }
            catch (Exception e)
            {
                Log.Warn("Pipe client: " + e.Message);
            }
        }
    }

    private static PipeSecurity Security()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        // A client opening the pipe for reading and writing asks for these rights.
        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance | PipeAccessRights.ReadPermissions | PipeAccessRights.Synchronize,
            AccessControlType.Allow));
        return security;
    }
}
