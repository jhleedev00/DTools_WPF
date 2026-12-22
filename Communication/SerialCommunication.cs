using System;
using System.IO.Ports;
using System.Threading;
using System.Threading.Tasks;

namespace DTools_WPF.Communication
{
    internal class SerialCommunication : ICommunication
    {
        private SerialPort? _serialPort;
        private readonly object _syncLock = new();

        public string PortName { get; set; } = string.Empty;
        public int BaudRate { get; set; } = 9600;
        public int DataBits { get; set; } = 8;
        public Parity Parity { get; set; } = Parity.None;
        public StopBits StopBits { get; set; } = StopBits.One;

        public bool IsConnected => _serialPort?.IsOpen ?? false;

        public event Action<bool>? ConnectionChanged;
        public event Action<byte[]>? DataReceived;
        public event Action<string>? ErrorOccurred;

        public static string[] GetAvailablePorts() => SerialPort.GetPortNames();

        public Task<bool> ConnectAsync(CancellationToken ct = default)
        {
            if (IsConnected)
            {
                return Task.FromResult(true);
            }

            if (string.IsNullOrWhiteSpace(PortName))
            {
                ErrorOccurred?.Invoke("시리얼 포트를 선택하세요.");
                ConnectionChanged?.Invoke(false);
                return Task.FromResult(false);
            }

            try
            {
                ct.ThrowIfCancellationRequested();

                var port = new SerialPort(PortName, BaudRate, Parity, DataBits, StopBits)
                {
                    ReadTimeout = 500,
                    WriteTimeout = 500
                };
                port.DataReceived += OnSerialDataReceived;
                port.ErrorReceived += OnSerialErrorReceived;
                port.Open();

                lock (_syncLock)
                {
                    _serialPort = port;
                }

                ConnectionChanged?.Invoke(true);
                return Task.FromResult(true);
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"시리얼 연결 실패: {ex.Message}");
                ConnectionChanged?.Invoke(false);
                return Task.FromResult(false);
            }
        }

        public Task DisconnectAsync()
        {
            SerialPort? portToClose;
            lock (_syncLock)
            {
                portToClose = _serialPort;
                _serialPort = null;
            }

            if (portToClose != null)
            {
                try
                {
                    portToClose.DataReceived -= OnSerialDataReceived;
                    portToClose.ErrorReceived -= OnSerialErrorReceived;
                    if (portToClose.IsOpen)
                    {
                        portToClose.Close();
                    }
                }
                catch (Exception ex)
                {
                    ErrorOccurred?.Invoke($"시리얼 종료 오류: {ex.Message}");
                }
                finally
                {
                    portToClose.Dispose();
                }
            }

            ConnectionChanged?.Invoke(false);
            return Task.CompletedTask;
        }

        public Task SendAsync(byte[] data, CancellationToken ct = default)
        {
            if (data == null || data.Length == 0)
            {
                return Task.CompletedTask;
            }

            SerialPort? port;
            lock (_syncLock)
            {
                port = _serialPort;
            }

            if (port == null || !port.IsOpen)
            {
                ErrorOccurred?.Invoke("시리얼 포트가 열려 있지 않습니다.");
                return Task.CompletedTask;
            }

            return Task.Run(() =>
            {
                try
                {
                    ct.ThrowIfCancellationRequested();
                    port.Write(data, 0, data.Length);
                }
                catch (OperationCanceledException)
                {
                    // 취소됨
                }
                catch (Exception ex)
                {
                    ErrorOccurred?.Invoke($"시리얼 전송 실패: {ex.Message}");
                }
            }, ct);
        }

        private void OnSerialDataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            if (sender is not SerialPort port || !port.IsOpen)
            {
                return;
            }

            try
            {
                int bytesToRead = port.BytesToRead;
                if (bytesToRead <= 0)
                {
                    return;
                }

                byte[] buffer = new byte[bytesToRead];
                int read = port.Read(buffer, 0, bytesToRead);
                if (read > 0)
                {
                    if (read < buffer.Length)
                    {
                        Array.Resize(ref buffer, read);
                    }
                    DataReceived?.Invoke(buffer);
                }
            }
            catch (Exception ex)
            {
                ErrorOccurred?.Invoke($"시리얼 수신 오류: {ex.Message}");
            }
        }

        private void OnSerialErrorReceived(object sender, SerialErrorReceivedEventArgs e)
        {
            ErrorOccurred?.Invoke($"시리얼 포트 오류: {e.EventType}");
        }

        public void Dispose()
        {
            DisconnectAsync().GetAwaiter().GetResult();
        }
    }
}
