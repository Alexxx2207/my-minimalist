using System.ServiceProcess;

namespace MyMinimalist.Blocking;

/// <summary>The Windows service wrapper around <see cref="Guard"/>. Runs as LocalSystem, starts with Windows.</summary>
internal sealed class GuardService : ServiceBase
{
    private Guard? guard;

    public GuardService()
    {
        ServiceName = AppInfo.ServiceName;
        AutoLog = false;
        CanStop = true; // Windows needs to stop it at shutdown; only SYSTEM may otherwise (see Hardening)
        CanShutdown = true;
        CanPauseAndContinue = false;
        CanHandlePowerEvent = true;
        CanHandleSessionChangeEvent = true;
    }

    protected override void OnStart(string[] args)
    {
        guard = new Guard();
        guard.Start();
    }

    protected override void OnStop() => guard?.Stop();

    protected override void OnShutdown() => guard?.Stop();

    protected override bool OnPowerEvent(PowerBroadcastStatus powerStatus)
    {
        if (powerStatus is PowerBroadcastStatus.ResumeSuspend or PowerBroadcastStatus.ResumeAutomatic) guard?.OnResume();
        return true;
    }

    /// <summary>Someone signed in or unlocked: start their tray agent now rather than at the next check.</summary>
    protected override void OnSessionChange(SessionChangeDescription changeDescription) => guard?.Kick();
}
