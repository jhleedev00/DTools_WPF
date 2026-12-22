using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace DTools_WPF.Communication
{
    internal class UdpCommunication : ICommunication
    {
        private UdpClient? _udpClient;
        private IPEndPoint? _remoteEndPoint;
        private CancellationTokenSource? _receiveCts;
        private Task? _receiveTask;
        private bool _isConnected;

        public string RemoteIp { get; set; } = "127.0.0.1";
        public int TxPort { get; set; } = 20000;
        public int RxPort { get; set; } = 20000;

        public bool IsConnected => _isConnected;

        public event Action<bool>? ConnectionChanged;
        public event Action<byte[]>? DataReceived;
        public event Action<string>? ErrorOccurred;

        public Task<bool> ConnectAsync(CancellationToken ct = default)
        {
            if (_isConnected)
            {
                return Task.FromResult(true);
            }

            if (!IPAddress.TryParse(RemoteIp, out var ipAddress))
            {
                ErrorOccurred?.Invoke($"잘못된 IP 주소입니다: {RemoteIp}");
                ConnectionChanged?.Invoke(false);
                return Task.FromResult(false);
            }

            if (TxPort < 1 || TxPort > 65535 || RxPort < 1 || RxPort > 65535)
            {
                ErrorOccurred?.Invoke("UDP 포트는 1~65535 범위여야 합니다.");
                ConnectionChanged?.Invoke(false);
                return Task.FromResult(false);
            }

            try
            {
                ct.ThrowIfCancellationRequested();

                _remoteEndPoint = new IPEndPoint(ipAddress, TxPort);
                _udpClient = new UdpClient(RxPort);
                _receiveCts = new CancellationTokenSource();
                _isConnected = true;

                _receiveTask = Task.Run(() => ReceiveLoopAsync(_udpClient, _receiveCts.Token));
                ConnectionChanged?.Invoke(true);
                return Task.FromResult(true);
            }
            catch (Exception ex)
            {
                Cleanup();
                ErrorOccurred?.Invoke($"UDP 열기 실패: {ex.Message}");
                ConnectionChanged?.Invoke(false);
                return Task.FromResult(false);
            }
        }

        public async Task DisconnectAsync()
        {
            bool wasConnected = _isConnected;
            var taskToAwait = _receiveTask;
            Cleanup();

            if (taskToAwait != null)
            {
                try
                {
                    await taskToAwait.ConfigureAwait(false);
                }
                catch
                {
                    // 종료 중 발생한 예외 무시
                }
            }

            if (wasConnected)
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

            var client = _udpClient;
            var remote = _remoteEndPoint;
            if (!_isConnected || client == null || remote == null)
            {
                ErrorOccurred?.Invoke("UDP가 연결되어 있지 않습니다.");
                return;
            }

            try
            {
                await client.SendAsync(data, remote, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // 취소됨
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"UDP 전송 실패: {ex.Message}");
            }
        }

        private async Task ReceiveLoopAsync(UdpClient client, CancellationToken ct)
        {
            try
            {
                while (!ct.IsCancellationRequested)
                {
                    var result = await client.ReceiveAsync(ct).ConfigureAwait(false);
                    if (result.Buffer.Length > 0)
                    {
                        DataReceived?.Invoke(result.Buffer);
                    }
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
                ErrorOccurred?.Invoke($"UDP 수신 오류: {ex.Message}");
            }
        }

        private void Cleanup()
        {
            _isConnected = false;
            try
            {
                _receiveCts?.Cancel();
            }
            catch { }

            try
            {
                _udpClient?.Close();
                _udpClient?.Dispose();
            }
            catch { }

            _receiveCts?.Dispose();
            _receiveCts = null;
            _udpClient = null;
            _remoteEndPoint = null;
            _receiveTask = null;
        }

        public void Dispose()
        {
            DisconnectAsync().GetAwaiter().GetResult();
        }
    }
}
