using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace DTools_WPF.Communication
{
    internal class TcpCommunication : ICommunication
    {
        private TcpClient? _tcpClient;
        private TcpListener? _listener;
        private NetworkStream? _stream;
        private CancellationTokenSource? _receiveCts;
        private CancellationTokenSource? _listenCts;
        private Task? _receiveTask;
        private Task? _listenTask;
        private readonly object _syncLock = new();

        public string RemoteIp { get; set; } = "127.0.0.1";
        public int Port { get; set; } = 20000;

        public bool IsConnected => _tcpClient?.Connected ?? false;
        public bool IsListening { get; private set; }

        public event Action<bool>? ConnectionChanged;
        public event Action<bool>? ListeningChanged;
        public event Action<byte[]>? DataReceived;
        public event Action<string>? ErrorOccurred;

        public async Task<bool> ConnectAsync(CancellationToken ct = default)
        {
            if (IsConnected)
            {
                return true;
            }

            if (!IPAddress.TryParse(RemoteIp, out var ipAddress))
            {
                ErrorOccurred?.Invoke($"잘못된 IP 주소입니다: {RemoteIp}");
                ConnectionChanged?.Invoke(false);
                return false;
            }

            if (Port < 1 || Port > 65535)
            {
                ErrorOccurred?.Invoke("TCP 포트는 1~65535 범위여야 합니다.");
                ConnectionChanged?.Invoke(false);
                return false;
            }

            try
            {
                var client = new TcpClient();
                await client.ConnectAsync(ipAddress, Port, ct).ConfigureAwait(false);
                AttachClient(client);
                return true;
            }
            catch (OperationCanceledException)
            {
                ConnectionChanged?.Invoke(false);
                return false;
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"TCP 연결 실패: {ex.Message}");
                ConnectionChanged?.Invoke(false);
                return false;
            }
        }

        public Task<bool> StartListenAsync(CancellationToken ct = default)
        {
            if (IsListening)
            {
                return Task.FromResult(true);
            }

            if (Port < 1 || Port > 65535)
            {
                ErrorOccurred?.Invoke("TCP 포트는 1~65535 범위여야 합니다.");
                ListeningChanged?.Invoke(false);
                return Task.FromResult(false);
            }

            try
            {
                ct.ThrowIfCancellationRequested();

                var listener = new TcpListener(IPAddress.Any, Port);
                listener.Start();

                lock (_syncLock)
                {
                    _listener = listener;
                    _listenCts = new CancellationTokenSource();
                    IsListening = true;
                }

                ListeningChanged?.Invoke(true);
                _listenTask = Task.Run(() => AcceptLoopAsync(listener, _listenCts.Token));
                return Task.FromResult(true);
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"TCP 리슨 시작 실패: {ex.Message}");
                StopListenAsync().GetAwaiter().GetResult();
                return Task.FromResult(false);
            }
        }

        public async Task StopListenAsync()
        {
            TcpListener? listener;
            CancellationTokenSource? cts;
            Task? listenTask;
            bool wasListening;

            lock (_syncLock)
            {
                wasListening = IsListening;
                IsListening = false;
                listener = _listener;
                cts = _listenCts;
                listenTask = _listenTask;
                _listener = null;
                _listenCts = null;
                _listenTask = null;
            }

            try { cts?.Cancel(); } catch { }
            try { listener?.Stop(); } catch { }
            cts?.Dispose();

            if (listenTask != null)
            {
                try
                {
                    await listenTask.ConfigureAwait(false);
                }
                catch { }
            }

            if (wasListening)
            {
                ListeningChanged?.Invoke(false);
            }
        }

        public async Task DisconnectAsync()
        {
            await DisconnectClientAsync().ConfigureAwait(false);
            await StopListenAsync().ConfigureAwait(false);
        }

        public async Task DisconnectClientAsync()
        {
            TcpClient? client;
            NetworkStream? stream;
            CancellationTokenSource? cts;
            Task? receiveTask;
            bool hadClient;

            lock (_syncLock)
            {
                client = _tcpClient;
                stream = _stream;
                cts = _receiveCts;
                receiveTask = _receiveTask;
                hadClient = client != null;

                _tcpClient = null;
                _stream = null;
                _receiveCts = null;
                _receiveTask = null;
            }

            try { cts?.Cancel(); } catch { }
            try { stream?.Close(); } catch { }
            try { client?.Close(); } catch { }
            try { client?.Dispose(); } catch { }
            cts?.Dispose();

            if (receiveTask != null)
            {
                try
                {
                    await receiveTask.ConfigureAwait(false);
                }
                catch { }
            }

            if (hadClient)
            {
                ConnectionChanged?.Invoke(false);
            }
        }

        public async Task SendAsync(byte[] data, CancellationToken ct = default)
        {
            if (data == null || data.Length == 0)
            {
                return;
            }

            NetworkStream? stream;
            lock (_syncLock)
            {
                stream = _stream;
            }

            if (stream == null || !IsConnected)
            {
                ErrorOccurred?.Invoke("TCP가 연결되어 있지 않습니다.");
                return;
            }

            try
            {
                await stream.WriteAsync(data, ct).ConfigureAwait(false);
                await stream.FlushAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // 취소됨
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"TCP 전송 실패: {ex.Message}");
                await DisconnectClientAsync().ConfigureAwait(false);
            }
        }

        private void AttachClient(TcpClient client)
        {
            NetworkStream stream = client.GetStream();
            CancellationTokenSource cts;

            lock (_syncLock)
            {
                _tcpClient = client;
                _stream = stream;
                _receiveCts = new CancellationTokenSource();
                cts = _receiveCts;
            }

            ConnectionChanged?.Invoke(true);
            _receiveTask = Task.Run(() => ReceiveLoopAsync(client, stream, cts.Token));
        }

        private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var acceptedClient = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);

                    // 기존 클라이언트 연결이 있다면 교체
                    await DisconnectClientAsync().ConfigureAwait(false);
                    AttachClient(acceptedClient);
                }
            }
            catch (OperationCanceledException)
            {
                // 정상 종료
            }
            catch (ObjectDisposedException)
            {
                // 정상 종료
            }
            catch (SocketException ex) when (ct.IsCancellationRequested || ex.SocketErrorCode == SocketError.Interrupted)
            {
                // 정상 종료
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"TCP 수락 오류: {ex.Message}");
            }
        }

        private async Task ReceiveLoopAsync(TcpClient client, NetworkStream stream, CancellationToken ct)
        {
            byte[] buffer = new byte[4096];
            bool disconnectedByPeer = false;

            try
            {
                while (!ct.IsCancellationRequested)
                {
                    int read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
                    if (read == 0)
                    {
                        disconnectedByPeer = true;
                        break;
                    }

                    byte[] received = new byte[read];
                    Buffer.BlockCopy(buffer, 0, received, 0, read);
                    DataReceived?.Invoke(received);
                }
            }
            catch (OperationCanceledException)
            {
                // 정상 종료
            }
            catch (ObjectDisposedException)
            {
                // 정상 종료
            }
            catch (Exception ex)
            {
                if (!ct.IsCancellationRequested)
                {
                    ErrorOccurred?.Invoke($"TCP 수신 오류: {ex.Message}");
                    disconnectedByPeer = true;
                }
            }
            finally
            {
                if (disconnectedByPeer)
                {
                    bool shouldNotify = false;
                    lock (_syncLock)
                    {
                        if (ReferenceEquals(_tcpClient, client))
                        {
                            _tcpClient = null;
                            _stream = null;
                            _receiveCts?.Dispose();
                            _receiveCts = null;
                            _receiveTask = null;
                            shouldNotify = true;
                        }
                    }

                    try { stream.Close(); } catch { }
                    try { client.Close(); client.Dispose(); } catch { }

                    if (shouldNotify)
                    {
                        ConnectionChanged?.Invoke(false);
                    }
                }
            }
        }

        public void Dispose()
        {
            DisconnectAsync().GetAwaiter().GetResult();
        }
    }
}
