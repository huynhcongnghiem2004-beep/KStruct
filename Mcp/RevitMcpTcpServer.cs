using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SDK_HD.KStruct.Mcp
{
    /// <summary>
    /// TCP JSON-line server (127.0.0.1:9878) tương thích với Node.js MCP STDIO proxy.
    /// Không phụ thuộc Revit API để có thể unit test độc lập.
    /// </summary>
    public sealed class RevitMcpTcpServer : IDisposable
    {
        public const int DefaultPort = 9878;

        private readonly Func<RevitMcpRequest, object> _handler;
        private readonly object _sync = new object();
        private TcpListener _listener;
        private CancellationTokenSource _cts;
        private Task _acceptLoop;

        public int Port { get; private set; }
        public bool IsRunning { get; private set; }
        public string LastError { get; private set; }

        public RevitMcpTcpServer(Func<RevitMcpRequest, object> handler, int port = DefaultPort)
        {
            _handler = handler ?? throw new ArgumentNullException(nameof(handler));
            Port = port;
        }

        public void Start()
        {
            lock (_sync)
            {
                if (IsRunning) return;
                LastError = null;
                try
                {
                    _cts = new CancellationTokenSource();
                    _listener = new TcpListener(IPAddress.Loopback, Port);
                    _listener.Start();
                    Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
                    IsRunning = true;
                    _acceptLoop = Task.Run(() => AcceptLoopAsync(_cts.Token));
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    StopInternal();
                    throw;
                }
            }
        }

        public void Stop()
        {
            lock (_sync)
            {
                StopInternal();
            }
        }

        private void StopInternal()
        {
            IsRunning = false;
            try { _cts?.Cancel(); } catch { }
            try { _listener?.Stop(); } catch { }
            _listener = null;
            _cts?.Dispose();
            _cts = null;
        }

        private async Task AcceptLoopAsync(CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (SocketException)
                {
                    if (ct.IsCancellationRequested) break;
                    continue;
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                    if (ct.IsCancellationRequested) break;
                    continue;
                }

                _ = Task.Run(() => HandleClientAsync(client, ct), ct);
            }
        }

        private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 30000;
                    client.SendTimeout = 30000;
                    using (NetworkStream stream = client.GetStream())
                    using (var reader = new StreamReader(stream, new UTF8Encoding(false), false, 4096, leaveOpen: true))
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, leaveOpen: true) { NewLine = "\n", AutoFlush = true })
                    {
                        string line = await reader.ReadLineAsync().ConfigureAwait(false);
                        if (string.IsNullOrWhiteSpace(line) || ct.IsCancellationRequested)
                            return;

                        string responseJson = ProcessLine(line);
                        await writer.WriteLineAsync(responseJson).ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    LastError = ex.Message;
                }
            }
        }

        public string ProcessLine(string line)
        {
            object requestId = null;
            try
            {
                RevitMcpRequest req = RevitMcpJson.ParseRequest(line);
                requestId = req.Id;
                if (string.IsNullOrWhiteSpace(req.Method))
                    return RevitMcpJson.SerializeResponse(requestId, null, "Thiếu trường 'method' trong request.");

                object result = _handler(req);
                return RevitMcpJson.SerializeResponse(requestId, result, null);
            }
            catch (Exception ex)
            {
                return RevitMcpJson.SerializeResponse(requestId, null, ex.Message);
            }
        }

        public void Dispose()
        {
            Stop();
        }
    }
}
