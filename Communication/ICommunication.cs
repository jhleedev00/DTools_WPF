using System;
using System.Collections.Generic;
using System.Text;

namespace DTools_WPF.Communication
{

    internal interface ICommunication
    {
        //현재 연결 여부
        bool IsConnected { get; }

        event Action<bool>? ConnectionChange;
        event Action<byte[]>? DataReceived;
        event Action<string>? ErrorOccurred;

        Task<bool> ConnectAsync(CancellationToken ct = default);
        Task DisconnectAsync();
        Task SendAsync(byte[] data, CancellationToken ct = default);
    }
}
