using System;
using System.ServiceProcess;
using System.Threading.Tasks;

namespace MyMinimalist.Setup;

/// <summary>Looks at the service from outside, as the window, tray agent or installer.</summary>
internal static class ServiceControl
{
    public static bool Exists()
    {
        try
        {
            using var service = new ServiceController(AppInfo.ServiceName);
            _ = service.Status;
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public static bool IsRunning()
    {
        try
        {
            using var service = new ServiceController(AppInfo.ServiceName);
            return service.Status == ServiceControllerStatus.Running;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Starts the service if it's stopped. Allowed for any signed-in user. True if it's running afterwards.</summary>
    public static bool TryStart(TimeSpan wait)
    {
        try
        {
            using var service = new ServiceController(AppInfo.ServiceName);
            if (service.Status == ServiceControllerStatus.Stopped) service.Start();
            service.WaitForStatus(ServiceControllerStatus.Running, wait);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static Task<bool> TryStartAsync() => Task.Run(() => TryStart(TimeSpan.FromSeconds(10)));
}
