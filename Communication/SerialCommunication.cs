using System;
using System.Collections.Generic;
using System.Text;
using System.IO.Ports;
using System.DirectoryServices.ActiveDirectory;

namespace DTools_WPF.Communication
{
    //internal class SerialCommunication : ICommunication
    //{
    //    private SerialPort? _serialPort;
    //    public string PortName { get; set; } = "Refresh";
    //    public int BaudRate { get; set; } = 9600;
    //    public int DataBits { get; set; } = 8;
    //    public Parity Parity { get; set; } = Parity.None;
    //    public StopBits StopBits { get; set; } = StopBits.One;

    //    public bool IsConnected => _serialPort?.IsOpen ?? false;

    //    public static string[] GetAvailablePorts() => SerialPort.GetPortNames();

    //    public Task<bool> ConnectAsync(CancellationToken ct = default)
    //    {
    //        try
    //        {
    //            if (IsConnected) { return Task.FromResult(true); }
    //            _serialPort = new SerialPort(PortName, BaudRate, Parity, DataBits, StopBits)
    //            {
    //                ReadTimeout = 500,
    //                WriteTimeout = 500
    //            };

    //            _serialPort.Open();
    //            ConnectionChanged?.Invoke(true);
    //            return Task.FromResult(true);
    //        }
    //        catch(Exception ex)
    //        {
    //            ErrorOccurred?.Invoke($"시리얼 연결 실패: {ex.Message}");
    //            ConnectionChanged?.Invoke(false);
    //            return Task.FromResult(false);
    //        }
    //    }
    //    public Task DisconnectAsync()
    //    {
    //        if(_serialPort != null)
    //        {
    //            if(_serialPort.IsOpen) { _serialPort.Close(); }
    //            _serialPort.Dispose();
    //            _serialPort = null;
    //        }
    //        ConnectionChanged?.Invoke(false);
    //        return Task.CompletedTask;
    //    }
    //    public void Dispose()
    //    {
    //        _ = DisconnectAsync();
    //    }
    //}
}
