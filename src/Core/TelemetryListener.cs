using System.Net;
using System.Net.Sockets;

namespace OpenG27.Core;

/// <summary>
/// Listens for Wreckfest 2 "Pino" UDP telemetry on the loopback interface and
/// raises <see cref="MainReceived"/> for every decoded Main packet. Mirrors
/// <see cref="G27Device"/>'s lifecycle style: a background receive thread with
/// a receive-timeout loop that can be stopped cleanly, and status/error
/// surfaced via events (rather than thrown) so the UI can display them.
///
/// Framework-agnostic: <see cref="MainReceived"/> and <see cref="StatusChanged"/>
/// are raised on the background receive thread. Callers that touch UI must
/// marshal to their UI thread themselves.
/// </summary>
public sealed class TelemetryListener : ITelemetrySource
{
    /// <summary>Default WF2 telemetry UDP port (savegame telemetry config.json).</summary>
    public const int DefaultPort = 23123;

    private readonly int _port;
    private readonly TelemetryTryParse _parse;
    private readonly bool _raiseOnChangeOnly;
    private Wf2Telemetry _last;

    private UdpClient? _client;
    private Thread? _receiveThread;
    private volatile bool _running;
    private long _packetCount;
    private long _mainCount;

    /// <param name="port">UDP port to bind on loopback (defaults to <see cref="DefaultPort"/>).</param>
    /// <param name="parse">Datagram parser (defaults to Wreckfest 2 Pino).</param>
    /// <param name="raiseOnChangeOnly">Skip frames identical to the last one, so a game that keeps sending a frozen
    /// frame while paused goes stale and the App centers the wheel.</param>
    public TelemetryListener(int port = DefaultPort, TelemetryTryParse? parse = null, bool raiseOnChangeOnly = false)
    {
        _port = port;
        _parse = parse ?? PinoTelemetry.TryParseMain;
        _raiseOnChangeOnly = raiseOnChangeOnly;
    }

    /// <summary>Raised for every successfully decoded Main packet.</summary>
    public event Action<Wf2Telemetry>? MainReceived;

    /// <summary>Human-readable status/lifecycle messages (bind result, bind failure, stop).</summary>
    public event Action<string>? StatusChanged;

    /// <summary>True once <see cref="Start"/> has successfully bound the socket.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>The port this listener was configured for.</summary>
    public int Port => _port;

    /// <summary>Total datagrams received (including non-Main packets).</summary>
    public long PacketCount => Interlocked.Read(ref _packetCount);

    /// <summary>Total Main packets decoded and raised via <see cref="MainReceived"/>.</summary>
    public long MainPacketCount => Interlocked.Read(ref _mainCount);

    /// <summary>
    /// Binds a UDP socket to <c>127.0.0.1:port</c> and starts the background
    /// receive loop. On a bind failure (e.g. the port is already in use by
    /// another telemetry consumer) this does NOT throw: it raises a
    /// <see cref="StatusChanged"/> message and leaves <see cref="IsRunning"/>
    /// false, so the UI stays alive.
    /// </summary>
    public void Start()
    {
        Stop();

        try
        {
            // Bind explicitly to loopback: WF2 sends telemetry to 127.0.0.1,
            // and binding narrowly avoids grabbing traffic on other NICs.
            _client = new UdpClient(new IPEndPoint(IPAddress.Loopback, _port));
            _client.Client.ReceiveTimeout = 300; // mirror G27Device's read-timeout loop
        }
        catch (SocketException ex)
        {
            _client = null;
            StatusChanged?.Invoke($"Telemetry bind failed on 127.0.0.1:{_port} ({ex.SocketErrorCode}). Is another app using the port?");
            return;
        }

        _running = true;
        IsRunning = true;
        _receiveThread = new Thread(ReceiveLoop) { IsBackground = true, Name = "WF2-Telemetry" };
        _receiveThread.Start();
        StatusChanged?.Invoke($"Telemetry listening on 127.0.0.1:{_port}");
    }

    /// <summary>
    /// Blocking receive loop on its own background thread. A receive timeout is
    /// expected (no packet yet) and keeps the loop alive; a socket error while
    /// still running is reported once and ends the loop.
    /// </summary>
    private void ReceiveLoop()
    {
        var remote = new IPEndPoint(IPAddress.Any, 0);
        while (_running)
        {
            byte[] datagram;
            try
            {
                datagram = _client!.Receive(ref remote);
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
            {
                continue; // no packet within the timeout window — keep looping
            }
            catch (Exception ex)
            {
                if (_running)
                    StatusChanged?.Invoke($"Telemetry receive stopped: {ex.Message}");
                break;
            }

            Interlocked.Increment(ref _packetCount);

            if (_parse(datagram, out Wf2Telemetry data))
            {
                if (_raiseOnChangeOnly && data.FfbForce == _last.FfbForce && data.Rpm == _last.Rpm
                    && data.PlayerStatusFlags == _last.PlayerStatusFlags)
                    continue;
                _last = data;
                Interlocked.Increment(ref _mainCount);
                MainReceived?.Invoke(data);
            }
        }
    }

    /// <summary>Stops the receive loop and closes the socket. Safe to call repeatedly.</summary>
    public void Stop()
    {
        _running = false;
        IsRunning = false;

        try { _client?.Close(); } catch { /* best effort */ }
        try { _receiveThread?.Join(500); } catch { /* best effort */ }
        _receiveThread = null;

        try { _client?.Dispose(); } catch { /* best effort */ }
        _client = null;
    }

    /// <summary>No raw dump for UDP: WF2 already has a golden fixture, and other packet types may carry player names.</summary>
    public IReadOnlyDictionary<string, byte[]> CaptureRaw() => new Dictionary<string, byte[]>();

    public void Dispose() => Stop();
}
