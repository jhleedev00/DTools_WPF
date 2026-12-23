using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using DTools_WPF.Communication;

namespace DTools_WPF.Protocols
{
    internal class ModbusTCPClient
    {
        private readonly TcpCommunication _tcp;
        private readonly object _rxLock = new();
        private readonly List<byte> _rxBuffer = new();
        private readonly SemaphoreSlim _requestLock = new(1, 1);
        private readonly ConcurrentDictionary<ushort, TaskCompletionSource<byte[]>> _pending = new();

        private int _txIdCounter;

        public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(2);

        public ModbusTCPClient(TcpCommunication tcp)
        {
            _tcp = tcp ?? throw new ArgumentNullException(nameof(tcp));
            _tcp.DataReceived += OnDataReceived;
        }
        private static byte[] BuildFrame(ushort transactionId, byte unitId, byte[] pdu)
        {
            ushort length = (ushort)(1 + pdu.Length); // Unit ID(1B) + PDU
            byte[] frame = new byte[7 + pdu.Length];

            frame[0] = (byte)(transactionId >> 8);    // TxID High
            frame[1] = (byte)(transactionId & 0xFF);  // TxID Low
            frame[2] = 0x00;                          // Protocol ID High = 0
            frame[3] = 0x00;                          // Protocol ID Low  = 0
            frame[4] = (byte)(length >> 8);           // Length High
            frame[5] = (byte)(length & 0xFF);         // Length Low
            frame[6] = unitId;                        // Unit ID (1B)

            Buffer.BlockCopy(pdu, 0, frame, 7, pdu.Length); // PDU 복사
            return frame;
        }

        private void OnDataReceived(byte[] data)
        {
            List<byte[]> frames = new();

            lock (_rxLock)
            {
                _rxBuffer.AddRange(data);

                while (_rxBuffer.Count >= 7) // MBAP 헤더 최소 7B
                {
                    ushort protocolId = (ushort)((_rxBuffer[2] << 8) | _rxBuffer[3]);
                    if (protocolId != 0)
                    {
                        _rxBuffer.Clear();
                        break;
                    }

                    ushort length = (ushort)((_rxBuffer[4] << 8) | _rxBuffer[5]);
                    int frameLength = 6 + length; // 앞 6B + Length

                    if (_rxBuffer.Count < frameLength)
                    {
                        break; // 아직 덜 옴 → 다음 수신 대기
                    }

                    frames.Add(_rxBuffer.GetRange(0, frameLength).ToArray());
                    _rxBuffer.RemoveRange(0, frameLength);
                }
            }

            foreach (byte[] frame in frames)
            {
                ushort txId = (ushort)((frame[0] << 8) | frame[1]);
                if (_pending.TryRemove(txId, out var tcs))
                {
                    tcs.TrySetResult(frame);
                }
            }
        }

        public async Task<(byte[] Request, byte[] Response)> SendPduAsync(
            byte unitId,
            byte[] pdu,
            Action<byte[]>? onSending = null,
            CancellationToken ct = default)
        {
            await _requestLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                ushort txId = (ushort)Interlocked.Increment(ref _txIdCounter);
                byte[] request = BuildFrame(txId, unitId, pdu);

                var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
                _pending[txId] = tcs;

                try
                {
                    onSending?.Invoke(request);
                    await _tcp.SendAsync(request, ct).ConfigureAwait(false);
                    byte[] response = await tcs.Task.WaitAsync(Timeout, ct).ConfigureAwait(false);
                    return (request, response);
                }
                finally
                {
                    _pending.TryRemove(txId, out _);
                }
            }
            finally
            {
                _requestLock.Release();
            }
        }
    }
}
