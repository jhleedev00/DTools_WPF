using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel.Design;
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

        public async Task<byte[]> SendPduAsync(byte unitId, byte[] pdu, Action<byte[]>? onSending = null, CancellationToken ct = default)
        {
            await _requestLock.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                ushort txId = (ushort)(++_txIdCounter); 
                byte[] request = BuildFrame(txId, unitId, pdu);

                var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
                _pending[txId] = tcs;

                try
                {
                    onSending?.Invoke(request);
                    await _tcp.SendAsync(request, ct).ConfigureAwait(false);
                    byte[] response = await tcs.Task.WaitAsync(Timeout, ct).ConfigureAwait(false);
                    return response;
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

        public async Task<ushort[]> ReadHoldingRegistersAsync(byte unitId, ushort startAddress, ushort quantity, Action<byte[]>? onSending = null, CancellationToken ct = default)
        {
            byte[] pdu = new byte[5];
            pdu[0] = 0x03; //FC03
            pdu[1] = (byte)(startAddress >> 8);
            pdu[2] = (byte)(startAddress & 0xFF);
            pdu[3] = (byte)(quantity >> 8);
            pdu[4] = (byte)(quantity & 0xFF);

            byte[] response = await SendPduAsync(unitId, pdu, onSending, ct); //헤더 붙혀서 보내기

            ushort[] registers = new ushort[quantity];
            for (int i = 0; i < quantity; i++)
            {
                int idx = 9 + i * 2;
                registers[i] = (ushort)((response[idx] << 8) | response[idx + 1]);
            }
            return registers;
        }
        public async Task WriteSingleHoldingRegisterAsync(byte unitId, ushort registerAddress, ushort value, Action<byte[]>? onSending = null, CancellationToken ct = default)
        {
            byte[] pdu = new byte[5];
            pdu[0] = 0x06; //FC06  
            pdu[1] = (byte)(registerAddress >> 8);
            pdu[2] = (byte)(registerAddress & 0xFF);
            pdu[3] = (byte)(value >> 8);
            pdu[4] = (byte)(value & 0xFF);

            byte[] response = await SendPduAsync(unitId, pdu, onSending, ct); //헤더 붙혀서 보내기
        }
        public async Task WriteMultipleHoldingRegistersAsync(byte unitId, ushort startAddress, ushort[] values, Action<byte[]>? onSending = null, CancellationToken ct = default)
        {
            byte byteCount = (byte)(values.Length * 2);
            byte[] pdu = new byte[6 + byteCount];
            pdu[0] = 0x10;                              // FC16
            pdu[1] = (byte)(startAddress >> 8);
            pdu[2] = (byte)(startAddress & 0xFF);
            pdu[3] = (byte)(values.Length >> 8);
            pdu[4] = (byte)(values.Length & 0xFF);
            pdu[5] = byteCount;

            for (int i = 0; i < values.Length; i++)
            {
                int idx = 6 + i * 2;
                pdu[idx] = (byte)(values[i] >> 8);
                pdu[idx + 1] = (byte)(values[i] & 0xFF);
            }

            byte[] response = await SendPduAsync(unitId, pdu, onSending, ct); //헤더 붙혀서 보내기
        }

        public async Task<bool[]> ReadCoilsAsync(byte unitId, ushort startAdress, ushort quantity, Action<byte[]>? onSending = null, CancellationToken ct = default)
        {
            byte[] pdu = new byte[5];
            pdu[0] = 0x01; //FC01
            pdu[1] = (byte)(startAdress >> 8);
            pdu[2] = (byte)(startAdress & 0xFF);
            pdu[3] = (byte)(quantity >> 8);
            pdu[4] = (byte)(quantity & 0xFF);

            byte[] response = await SendPduAsync(unitId, pdu, onSending, ct);

            bool[] coils = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                coils[i] = (response[9 + (i / 8)] & (1 << (i % 8))) != 0;
            }
            return coils;
        }
        public async Task WriteSingleCoilsAsync(byte unitId, ushort coilAddress, bool value, Action<byte[]>? onSending = null, CancellationToken ct = default)
        { 
            byte[] pdu = new byte[5];
            pdu[0] = 0x05;
            pdu[1] = (byte)(coilAddress >> 8);
            pdu[2] = (byte)(coilAddress & 0xFF);
            pdu[3] = value ? (byte)0xFF : (byte)0x00;
            pdu[4] = 0x00;

            byte[] response = await SendPduAsync(unitId, pdu, onSending, ct);
        }
        public async Task WriteMultipleCoilsAsync(byte unitId, ushort startAddress, bool[] values, Action<byte[]>? onSending = null,CancellationToken ct = default)
        {
            byte byteCount = (byte)((values.Length + 7) / 8); 
            byte[] pdu = new byte[6 + byteCount];
            pdu[0] = 0x0F;                              
            pdu[1] = (byte)(startAddress >> 8);
            pdu[2] = (byte)(startAddress & 0xFF);
            pdu[3] = (byte)(values.Length >> 8);
            pdu[4] = (byte)(values.Length & 0xFF);
            pdu[5] = byteCount;

            for (int i = 0; i < values.Length; i++)
            {
                if (values[i])
                {
                    pdu[6 + (i / 8)] |= (byte)(1 << (i % 8));
                }
            }

            byte[] response = await SendPduAsync(unitId, pdu, onSending, ct);
        }
        public async Task<ushort[]> ReadInputRegistersAsync(byte unitId, ushort startAddress, ushort quantity, Action<byte[]>? onSending = null, CancellationToken ct = default)
        {
            byte[] pdu = new byte[5];
            pdu[0] = 0x04; //FC04
            pdu[1] = (byte)(startAddress >> 8);
            pdu[2] = (byte)(startAddress & 0xFF);
            pdu[3] = (byte)(quantity >> 8);
            pdu[4] = (byte)(quantity & 0xFF);

            byte[] response = await SendPduAsync(unitId, pdu, onSending, ct); //헤더 붙혀서 보내기

            ushort[] registers = new ushort[quantity];
            for (int i = 0; i < quantity; i++)
            {
                int idx = 9 + i * 2;
                registers[i] = (ushort)((response[idx] << 8) | response[idx + 1]);
            }
            return registers;
        }
        public async Task<bool[]> ReadDiscreteInputsAsync(byte unitId, ushort startAdress, ushort quantity, Action<byte[]>? onSending = null, CancellationToken ct = default)
        {
            byte[] pdu = new byte[5];
            pdu[0] = 0x02; //FC01
            pdu[1] = (byte)(startAdress >> 8);
            pdu[2] = (byte)(startAdress & 0xFF);
            pdu[3] = (byte)(quantity >> 8);
            pdu[4] = (byte)(quantity & 0xFF);

            byte[] response = await SendPduAsync(unitId, pdu, onSending, ct);

            bool[] coils = new bool[quantity];
            for (int i = 0; i < quantity; i++)
            {
                coils[i] = (response[9 + (i / 8)] & (1 << (i % 8))) != 0;
            }
            return coils;
        }

    }
}
