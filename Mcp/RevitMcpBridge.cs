using System;
using System.Collections.Concurrent;
using System.Threading;
using Autodesk.Revit.UI;

namespace SDK_HD.KStruct.Mcp
{
    /// <summary>
    /// Cầu nối giữa TCP server (background thread) và Revit API (UI thread thông qua ExternalEvent).
    /// </summary>
    public sealed class RevitMcpBridge : IExternalEventHandler
    {
        private sealed class PendingWork
        {
            public RevitMcpRequest Request { get; }
            public ManualResetEventSlim Done { get; } = new ManualResetEventSlim(false);
            public object Result { get; set; }
            public Exception Error { get; set; }

            public PendingWork(RevitMcpRequest request)
            {
                Request = request;
            }
        }

        private const int DispatchTimeoutMs = 25000;
        private readonly ConcurrentQueue<PendingWork> _queue = new ConcurrentQueue<PendingWork>();
        private readonly object _sync = new object();
        private ExternalEvent _externalEvent;
        private RevitMcpTcpServer _server;

        public static RevitMcpBridge Instance { get; } = new RevitMcpBridge();

        public bool IsRunning => _server != null && _server.IsRunning;
        public int Port => _server?.Port ?? RevitMcpTcpServer.DefaultPort;
        public string LastError => _server?.LastError;

        private RevitMcpBridge()
        {
        }

        public void InitializeAndStart(int port = RevitMcpTcpServer.DefaultPort)
        {
            lock (_sync)
            {
                if (_externalEvent == null)
                    _externalEvent = ExternalEvent.Create(this);

                if (_server == null)
                    _server = new RevitMcpTcpServer(DispatchRequest, port);

                if (!_server.IsRunning)
                    _server.Start();
            }
        }

        public void Start(int port = RevitMcpTcpServer.DefaultPort)
        {
            InitializeAndStart(port);
        }

        public void Stop()
        {
            lock (_sync)
            {
                _server?.Stop();
                while (_queue.TryDequeue(out PendingWork pending))
                {
                    pending.Error = new OperationCanceledException("Revit MCP Server đã dừng.");
                    pending.Done.Set();
                }
            }
        }

        public void Shutdown()
        {
            Stop();
            lock (_sync)
            {
                _server?.Dispose();
                _server = null;
                try { _externalEvent?.Dispose(); } catch { }
                _externalEvent = null;
            }
        }

        private object DispatchRequest(RevitMcpRequest request)
        {
            string method = (request.Method ?? string.Empty).Trim().ToLowerInvariant();
            if (method == "ping")
            {
                return new System.Collections.Generic.Dictionary<string, object>
                {
                    ["status"] = "ok",
                    ["server"] = "kstruct-revit-mcp",
                    ["port"] = Port
                };
            }

            if (method == "get_api_docs")
                return RevitMcpHandlers.GetApiDocs();

            ExternalEvent ev;
            lock (_sync)
            {
                ev = _externalEvent;
            }

            if (ev == null)
                throw new InvalidOperationException("Revit MCP ExternalEvent chưa được khởi tạo.");

            var work = new PendingWork(request);
            _queue.Enqueue(work);

            ExternalEventRequest raiseStatus = ev.Raise();
            if (raiseStatus != ExternalEventRequest.Accepted && raiseStatus != ExternalEventRequest.Pending)
                throw new InvalidOperationException($"Revit từ chối ExternalEvent ({raiseStatus}). Hãy đóng hộp thoại modal trong Revit rồi thử lại.");

            if (!work.Done.Wait(DispatchTimeoutMs))
                throw new TimeoutException($"Revit không phản hồi trong {DispatchTimeoutMs / 1000}s (có thể Revit đang mở hộp thoại hoặc đang xử lý lệnh khác).");

            if (work.Error != null)
                throw work.Error;

            return work.Result;
        }

        public void Execute(UIApplication app)
        {
            while (_queue.TryDequeue(out PendingWork work))
            {
                try
                {
                    work.Result = RevitMcpHandlers.Execute(app, work.Request);
                }
                catch (Exception ex)
                {
                    work.Error = ex;
                }
                finally
                {
                    work.Done.Set();
                }
            }
        }

        public string GetName() => "KStruct Revit MCP Bridge";
    }
}
