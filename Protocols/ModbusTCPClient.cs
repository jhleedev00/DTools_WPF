using DTools_WPF.Communication;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using System.Windows;





namespace DTools_WPF.Protocols
{
    internal class ModbusTCPClient
    {
        private readonly TcpCommunication _tcp;

        private readonly object _rxLock = new();
        private readonly List<byte> _rxBuffer = new();

        public ModbusTCPClient(TcpCommunication tcp)
        {
            _tcp = tcp ?? throw new ArgumentNullException(nameof(tcp));
            _tcp.DataReceived += OnDataReceived;

        }
        private static byte[] BuildReadHoldingRegistersRequest(ushort transactionId, byte unitId, ushort startAddress, ushort quantity)
        {
            byte[] request = new byte[12];

            BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(0, 2), transactionId); // TxID
            BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(2, 2), 0); // Protocol ID = 0
            BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(4, 2), 6); // Length = 6
            request[6] = unitId;                                                        // Unit ID (1B)
            request[7] = 0x03;                                                          // FC03 (1B)
            BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(8, 2), startAddress);  // 시작 주소 (2B)
            BinaryPrimitives.WriteUInt16BigEndian(request.AsSpan(10, 2), quantity);     // 읽을 개수 (2B)

            return request;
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
                // Step 3에서 여기에 TxID 매칭을 넣을 예정!
            }
        }
    }
}
