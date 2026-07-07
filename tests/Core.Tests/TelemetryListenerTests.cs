using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using OpenG27FFB.Core;
using Xunit;

namespace Core.Tests;

public class TelemetryListenerTests
{
    private static byte[] LoadGoldenMainPacket()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "fixtures", "wf2-main-packet.hex");
        return Convert.FromHexString(File.ReadAllLines(path)[1].Trim());
    }

    // Pick an ephemeral free UDP port so parallel test runs don't collide.
    private static int FreeUdpPort()
    {
        using var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)probe.Client.LocalEndPoint!).Port;
    }

    [Fact]
    public void Start_binds_and_raises_MainReceived_for_a_real_packet()
    {
        int port = FreeUdpPort();
        using var listener = new TelemetryListener(port);

        Wf2Telemetry? received = null;
        using var got = new ManualResetEventSlim(false);
        listener.MainReceived += data => { received = data; got.Set(); };

        listener.Start();
        Assert.True(listener.IsRunning);

        using (var sender = new UdpClient())
        {
            byte[] packet = LoadGoldenMainPacket();
            sender.Send(packet, packet.Length, new IPEndPoint(IPAddress.Loopback, port));
        }

        Assert.True(got.Wait(TimeSpan.FromSeconds(5)), "MainReceived was not raised within timeout");
        Assert.NotNull(received);
        Assert.Equal(1109, received!.Value.Rpm);
        Assert.Equal(5600, received.Value.RpmMax);
        Assert.True(listener.MainPacketCount >= 1);
    }

    [Fact]
    public void Start_reports_status_instead_of_throwing_when_port_in_use()
    {
        int port = FreeUdpPort();

        // Hold the port so the listener's bind fails.
        using var hog = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));

        using var listener = new TelemetryListener(port);
        string? status = null;
        listener.StatusChanged += msg => status = msg;

        listener.Start(); // must NOT throw

        Assert.False(listener.IsRunning);
        Assert.NotNull(status);
        Assert.Contains("bind failed", status!, StringComparison.OrdinalIgnoreCase);
    }
}
