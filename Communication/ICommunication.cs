using System;
using System.Threading;
using System.Threading.Tasks;

namespace DTools_WPF.Communication
{
    internal interface ICommunication : IDisposable
    {
        // 현재 연결 여부
        bool IsConnected { get; }

        event Action<bool>? ConnectionChanged;
        event Action<byte[]>? DataReceived;
        event Action<string>? ErrorOccurred;

        Task<bool> ConnectAsync(CancellationToken ct = default);
        Task DisconnectAsync();
        Task SendAsync(byte[] data, CancellationToken ct = default);
    }
}
