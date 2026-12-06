using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Microsoft.Win32;

namespace MyMinimalist.Blocking;

/// <summary>
/// Asks a network time server what time it is, to tell whether this computer's clock is right.
/// The only thing the app sends over the network: a 48-byte time request, to the server Windows itself uses.
/// </summary>
internal static class Sntp
{
    private static readonly DateTime Era0 = new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Era1 = new(2036, 2, 7, 6, 28, 16, DateTimeKind.Utc);

    /// <summary>How far the network time is ahead of this clock; null if no server answered.</summary>
    public static TimeSpan? Offset()
    {
        foreach (var server in Servers())
        {
            var offset = Query(server);
            if (offset is not null) return offset;
        }
        return null;
    }

    /// <summary>The servers in Windows' own time settings ("time.windows.com,0x9 …"), then time.windows.com.</summary>
    private static IEnumerable<string> Servers()
    {
        var configured = Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\W32Time\Parameters", "NtpServer", null) as string;
        var servers = (configured ?? "")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => entry.Split(',')[0].Trim())
            .Where(name => name.Length > 0)
            .ToList();
        servers.Add("time.windows.com");
        return servers.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static TimeSpan? Query(string server)
    {
        try
        {
            var addresses = Dns.GetHostAddresses(server);
            var address = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? addresses.FirstOrDefault();
            if (address is null) return null;

            using var socket = new Socket(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            socket.ReceiveTimeout = 3000;
            socket.SendTimeout = 3000;
            socket.Connect(new IPEndPoint(address, 123));

            var request = new byte[48];
            request[0] = 0x1B; // version 3, client mode
            var sent = DateTime.UtcNow;
            socket.Send(request);
            var reply = new byte[48];
            var length = socket.Receive(reply);
            var received = DateTime.UtcNow;

            if (length < 48) return null;
            if ((reply[0] & 0x07) != 4) return null; // not a server reply
            if (reply[1] == 0) return null;          // stratum 0: "kiss of death", no time given
            var transmit = Timestamp(reply, 40);
            if (transmit is null) return null;

            var networkNow = transmit.Value + (received - sent) / 2;
            return networkNow - received;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static DateTime? Timestamp(byte[] data, int offset)
    {
        ulong seconds = ((ulong)data[offset] << 24) | ((ulong)data[offset + 1] << 16) | ((ulong)data[offset + 2] << 8) | data[offset + 3];
        ulong fraction = ((ulong)data[offset + 4] << 24) | ((ulong)data[offset + 5] << 16) | ((ulong)data[offset + 6] << 8) | data[offset + 7];
        if (seconds == 0 && fraction == 0) return null;
        // NTP seconds wrap in 2036; a value with the top bit clear is from after the wrap.
        var era = (seconds & 0x80000000) != 0 ? Era0 : Era1;
        var milliseconds = seconds * 1000 + fraction * 1000 / 0x100000000UL;
        return era.AddMilliseconds(milliseconds);
    }
}
