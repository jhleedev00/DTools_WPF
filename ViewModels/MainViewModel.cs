using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DTools_WPF.Communication;
using DTools_WPF.Protocols;
namespace DTools_WPF.ViewModels
{
    internal class MainViewModel : ViewModelBase, IDisposable
    {
        private readonly SerialCommunication _serial = new();
        private readonly UdpCommunication _udp = new();
        private readonly TcpCommunication _tcp = new();

        private readonly ModbusTCPClient _modbusTcp;
        private readonly Dispatcher _dispatcher;
        private readonly DispatcherTimer _autoSendTimer = new();
        private readonly DispatcherTimer _txLedTimer = new();
        private readonly DispatcherTimer _rxLedTimer = new();
        private ICommunication _activeComm;
        private string? _logFilePath;
        private bool _isAutoSending;
        private bool _isDisposed;

        // View 연동용 이벤트/델리게이트 (ViewModel이 컨트롤에 직접 의존하지 않도록 분리)
        public event Action<string, Brush>? LogEntryAdded;
        public event Action? LogCleared;
        public Func<string?>? RequestSaveLogPath { get; set; }
        public Func<int, Parity, StopBits, (int DataBits, Parity Parity, StopBits StopBits)?>? RequestSerialSettings { get; set; }
        public Action<byte, int>? RequestModbusSettings { get; set; }



        #region Communication Mode
        private bool _isSerialMode = true;
        public bool IsSerialMode
        {
            get => _isSerialMode;
            set
            {
                if (SetProperty(ref _isSerialMode, value) && value)
                {
                    OnPropertyChanged(nameof(IsModbusTcpActive));
                    _ = SwitchModeAsync(_serial);
                }
            }
        }

        private bool _isUdpMode;
        public bool IsUdpMode
        {
            get => _isUdpMode;
            set
            {
                if (SetProperty(ref _isUdpMode, value) && value)
                {
                    OnPropertyChanged(nameof(IsModbusTcpActive));
                    _ = SwitchModeAsync(_udp);
                }
            }
        }

        private bool _isTcpMode;
        public bool IsTcpMode
        {
            get => _isTcpMode;
            set
            {
                if (SetProperty(ref _isTcpMode, value) && value)
                {
                    OnPropertyChanged(nameof(IsModbusTcpActive));
                    _ = SwitchModeAsync(_tcp);
                }
            }
        }
        #endregion

        #region Serial Properties
        public ObservableCollection<string> AvailablePorts { get; } = new();
        public int[] BaudRates { get; } = { 9600, 19200, 38400, 57600, 115200 };

        private string? _selectedPort;
        public string? SelectedPort
        {
            get => _selectedPort;
            set => SetProperty(ref _selectedPort, value);
        }

        private int _selectedBaudRate = 9600;
        public int SelectedBaudRate
        {
            get => _selectedBaudRate;
            set => SetProperty(ref _selectedBaudRate, value);
        }

        private Brush _serialLedBrush = Brushes.Red;
        public Brush SerialLedBrush
        {
            get => _serialLedBrush;
            set => SetProperty(ref _serialLedBrush, value);
        }

        private string _serialOpenButtonText = "Open";
        public string SerialOpenButtonText
        {
            get => _serialOpenButtonText;
            set => SetProperty(ref _serialOpenButtonText, value);
        }
        #endregion

        #region UDP Properties
        private string _udpRemoteIp = "127.0.0.1";
        public string UdpRemoteIp
        {
            get => _udpRemoteIp;
            set => SetProperty(ref _udpRemoteIp, value);
        }

        private string _udpTxPort = "20000";
        public string UdpTxPort
        {
            get => _udpTxPort;
            set => SetProperty(ref _udpTxPort, value);
        }

        private string _udpRxPort = "20000";
        public string UdpRxPort
        {
            get => _udpRxPort;
            set => SetProperty(ref _udpRxPort, value);
        }

        private Brush _udpLedBrush = Brushes.Red;
        public Brush UdpLedBrush
        {
            get => _udpLedBrush;
            set => SetProperty(ref _udpLedBrush, value);
        }

        private string _udpConnectButtonText = "Connect";
        public string UdpConnectButtonText
        {
            get => _udpConnectButtonText;
            set => SetProperty(ref _udpConnectButtonText, value);
        }
        #endregion

        #region TCP Properties
        private string _tcpRemoteIp = "127.0.0.1";
        public string TcpRemoteIp
        {
            get => _tcpRemoteIp;
            set => SetProperty(ref _tcpRemoteIp, value);
        }

        private string _tcpPort = "20000";
        public string TcpPort
        {
            get => _tcpPort;
            set => SetProperty(ref _tcpPort, value);
        }

        private Brush _tcpLedBrush = Brushes.Red;
        public Brush TcpLedBrush
        {
            get => _tcpLedBrush;
            set => SetProperty(ref _tcpLedBrush, value);
        }

        private string _tcpConnectButtonText = "Connect";
        public string TcpConnectButtonText
        {
            get => _tcpConnectButtonText;
            set => SetProperty(ref _tcpConnectButtonText, value);
        }

        private string _tcpListenButtonText = "Listen";
        public string TcpListenButtonText
        {
            get => _tcpListenButtonText;
            set => SetProperty(ref _tcpListenButtonText, value);
        }

        private bool _isModbusTcpMode;
        public bool IsModbusTcpMode
        {
            get => _isModbusTcpMode;
            set
            {
                if (SetProperty(ref _isModbusTcpMode, value))
                {
                    OnPropertyChanged(nameof(IsModbusTcpActive));
                }
            }
        }

        public bool IsModbusTcpActive => IsTcpMode && IsModbusTcpMode;

        private byte _modbusUnitId = 1;
        public byte ModbusUnitId
        {
            get => _modbusUnitId;
            set => SetProperty(ref _modbusUnitId, value);
        }

        private int _modbusTimeoutMs = 2000;
        public int ModbusTimeoutMs
        {
            get => _modbusTimeoutMs;
            set => SetProperty(ref _modbusTimeoutMs, value);
        }

        private string _modbusStartAddress = "0";
        public string ModbusStartAddress
        {
            get => _modbusStartAddress;
            set => SetProperty(ref _modbusStartAddress, value);
        }

        private string _modbusQuantity = "4";
        public string ModbusQuantity
        {
            get => _modbusQuantity;
            set => SetProperty(ref _modbusQuantity, value);
        }

        private int _selectedMasterAreaIndex = 3; // 기본: Holding Registers
        public int SelectedMasterAreaIndex
        {
            get => _selectedMasterAreaIndex;
            set => SetProperty(ref _selectedMasterAreaIndex, value);
        }

        private bool _isModbusSlaveEnabled;
        public bool IsModbusSlaveEnabled
        {
            get => _isModbusSlaveEnabled;
            set => SetProperty(ref _isModbusSlaveEnabled, value);
        }

        public ObservableCollection<ModbusBitItem> MasterCoils { get; } = new();
        public ObservableCollection<ModbusBitItem> MasterDiscreteInputs { get; } = new();
        public ObservableCollection<ModbusRegisterItem> MasterInputRegisters { get; } = new();
        public ObservableCollection<ModbusRegisterItem> MasterHoldingRegisters { get; } = new();

        public ObservableCollection<ModbusBitItem> SlaveCoils { get; } = new();
        public ObservableCollection<ModbusBitItem> SlaveDiscreteInputs { get; } = new();
        public ObservableCollection<ModbusRegisterItem> SlaveInputRegisters { get; } = new();
        public ObservableCollection<ModbusRegisterItem> SlaveHoldingRegisters { get; } = new();
        #endregion

        #region Send Properties
        private string _sendText = string.Empty;
        public string SendText
        {
            get => _sendText;
            set => SetProperty(ref _sendText, value);
        }

        private bool _isTxAscii;
        public bool IsTxAscii
        {
            get => _isTxAscii;
            set => SetProperty(ref _isTxAscii, value);
        }

        private bool _isCrLf;
        public bool IsCrLf
        {
            get => _isCrLf;
            set => SetProperty(ref _isCrLf, value);
        }

        private bool _isAutoSend;
        public bool IsAutoSend
        {
            get => _isAutoSend;
            set
            {
                if (SetProperty(ref _isAutoSend, value))
                {
                    OnPropertyChanged(nameof(IsAutoSendIntervalEnabled));
                    SyncAutoSendTimer();
                }
            }
        }

        private bool _isAutoSendReceived = true;
        public bool IsAutoSendReceived
        {
            get => _isAutoSendReceived;
            set
            {
                if (SetProperty(ref _isAutoSendReceived, value))
                {
                    OnPropertyChanged(nameof(IsAutoSendIntervalEnabled));
                    SyncAutoSendTimer();
                }
            }
        }

        private bool _isAutoSendEverySec;
        public bool IsAutoSendEverySec
        {
            get => _isAutoSendEverySec;
            set
            {
                if (SetProperty(ref _isAutoSendEverySec, value))
                {
                    OnPropertyChanged(nameof(IsAutoSendIntervalEnabled));
                    SyncAutoSendTimer();
                }
            }
        }

        public bool IsAutoSendIntervalEnabled => IsAutoSend && IsAutoSendEverySec;

        private string _autoSendInterval = "1";
        public string AutoSendInterval
        {
            get => _autoSendInterval;
            set => SetProperty(ref _autoSendInterval, value);
        }
        #endregion

        #region Log Option Properties
        private bool _isHeaderLengthEnabled;
        public bool IsHeaderLengthEnabled
        {
            get => _isHeaderLengthEnabled;
            set => SetProperty(ref _isHeaderLengthEnabled, value);
        }

        private string _headerLength = "11";
        public string HeaderLength
        {
            get => _headerLength;
            set => SetProperty(ref _headerLength, value);
        }

        private bool _isDivisionLengthEnabled;
        public bool IsDivisionLengthEnabled
        {
            get => _isDivisionLengthEnabled;
            set => SetProperty(ref _isDivisionLengthEnabled, value);
        }

        private string _divisionLength = "8";
        public string DivisionLength
        {
            get => _divisionLength;
            set => SetProperty(ref _divisionLength, value);
        }

        private bool _isMaxLineLengthEnabled;
        public bool IsMaxLineLengthEnabled
        {
            get => _isMaxLineLengthEnabled;
            set => SetProperty(ref _isMaxLineLengthEnabled, value);
        }

        private string _maxLineWidth = "8";
        public string MaxLineWidth
        {
            get => _maxLineWidth;
            set => SetProperty(ref _maxLineWidth, value);
        }

        private string _maxLineCount = "3";
        public string MaxLineCount
        {
            get => _maxLineCount;
            set => SetProperty(ref _maxLineCount, value);
        }

        private bool _isPause;
        public bool IsPause
        {
            get => _isPause;
            set => SetProperty(ref _isPause, value);
        }

        private bool _isLogAscii;
        public bool IsLogAscii
        {
            get => _isLogAscii;
            set => SetProperty(ref _isLogAscii, value);
        }

        private bool _isTimeTag;
        public bool IsTimeTag
        {
            get => _isTimeTag;
            set => SetProperty(ref _isTimeTag, value);
        }

        private bool _isTxRxTag = true;
        public bool IsTxRxTag
        {
            get => _isTxRxTag;
            set => SetProperty(ref _isTxRxTag, value);
        }

        private bool _isSaveLog;
        public bool IsSaveLog
        {
            get => _isSaveLog;
            set
            {
                if (value == _isSaveLog)
                {
                    return;
                }

                if (value)
                {
                    string? path = RequestSaveLogPath?.Invoke();
                    if (!string.IsNullOrEmpty(path))
                    {
                        _logFilePath = path;
                        _isSaveLog = true;
                        StatusMessage = string.Empty;
                    }
                    else
                    {
                        _logFilePath = null;
                        _isSaveLog = false;
                    }
                }
                else
                {
                    _logFilePath = null;
                    _isSaveLog = false;
                }
                OnPropertyChanged();
            }
        }

        private string _statusMessage = string.Empty;
        public string StatusMessage
        {
            get => _statusMessage;
            set => SetProperty(ref _statusMessage, value);
        }

        private Brush _txLedBrush = Brushes.LightGray;
        public Brush TxLedBrush
        {
            get => _txLedBrush;
            set => SetProperty(ref _txLedBrush, value);
        }

        private Brush _rxLedBrush = Brushes.LightGray;
        public Brush RxLedBrush
        {
            get => _rxLedBrush;
            set => SetProperty(ref _rxLedBrush, value);
        }
        #endregion

        #region Commands
        public ICommand RefreshPortsCommand { get; }
        public ICommand ToggleSerialCommand { get; }
        public ICommand OpenSerialSettingsCommand { get; }
        public ICommand ToggleUdpCommand { get; }
        public ICommand ToggleTcpConnectCommand { get; }
        public ICommand ToggleTcpListenCommand { get; }
        public ICommand OpenModbusSettingsCommand { get; }
        public ICommand SendCommand { get; }
        public ICommand ClearSendCommand { get; }
        public ICommand ClearLogCommand { get; }
        public ICommand AdjustNumberCommand { get; }

        //ModbusSettingsWindow
        public ICommand ApplyModbusSettingsCommand { get; }

        public ICommand ModbusReadCommand { get; }
        public ICommand ModbusWriteCommand { get; }
        #endregion

        public MainViewModel()
        {
            _dispatcher = Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher;
            _activeComm = _serial;

            _modbusTcp = new ModbusTCPClient(_tcp);

            RefreshPortsCommand = new RelayCommand(RefreshSerialPorts);
            ToggleSerialCommand = new AsyncRelayCommand(ToggleSerialAsync);
            OpenSerialSettingsCommand = new RelayCommand(OpenSerialSettings);
            ToggleUdpCommand = new AsyncRelayCommand(ToggleUdpAsync);
            ToggleTcpConnectCommand = new AsyncRelayCommand(ToggleTcpConnectAsync);
            ToggleTcpListenCommand = new AsyncRelayCommand(ToggleTcpListenAsync);
            OpenModbusSettingsCommand = new RelayCommand(OpenModbusSettings);
            SendCommand = new AsyncRelayCommand(SendAsync);
            ClearSendCommand = new RelayCommand(() => SendText = string.Empty);
            ClearLogCommand = new RelayCommand(ClearLog);
            AdjustNumberCommand = new RelayCommand(AdjustNumber);

            //ModbusSettingsWindow
            ApplyModbusSettingsCommand = new RelayCommand(() =>
            {
                _modbusTcp.Timeout = TimeSpan.FromMilliseconds(ModbusTimeoutMs);
                StatusMessage = $"Modbus 설정 적용됨 (Unit ID: {ModbusUnitId}, Timeout: {ModbusTimeoutMs}ms)";
            });
            ModbusReadCommand = new AsyncRelayCommand(ModbusReadAsync);
            ModbusWriteCommand = new AsyncRelayCommand(ModbusWriteAsync);


            HookCommunicationEvents();
            RefreshSerialPorts();

            _autoSendTimer.Tick += AutoSendTimer_Tick;
            _txLedTimer.Interval = TimeSpan.FromMilliseconds(120);
            _txLedTimer.Tick += (_, _) => { TxLedBrush = Brushes.LightGray; _txLedTimer.Stop(); };
            _rxLedTimer.Interval = TimeSpan.FromMilliseconds(120);
            _rxLedTimer.Tick += (_, _) => { RxLedBrush = Brushes.LightGray; _rxLedTimer.Stop(); };
        }

        private void HookCommunicationEvents()
        {
            _serial.ConnectionChanged += OnSerialConnectionChanged;
            _serial.DataReceived += OnSerialDataReceived;
            _serial.ErrorOccurred += SetStatus;

            _udp.ConnectionChanged += OnUdpConnectionChanged;
            _udp.DataReceived += OnUdpDataReceived;
            _udp.ErrorOccurred += SetStatus;

            _tcp.ConnectionChanged += OnTcpConnectionChanged;
            _tcp.ListeningChanged += OnTcpListeningChanged;
            _tcp.DataReceived += OnTcpDataReceived;
            _tcp.ErrorOccurred += SetStatus;
        }

        private void UnhookCommunicationEvents()
        {
            _serial.ConnectionChanged -= OnSerialConnectionChanged;
            _serial.DataReceived -= OnSerialDataReceived;
            _serial.ErrorOccurred -= SetStatus;

            _udp.ConnectionChanged -= OnUdpConnectionChanged;
            _udp.DataReceived -= OnUdpDataReceived;
            _udp.ErrorOccurred -= SetStatus;

            _tcp.ConnectionChanged -= OnTcpConnectionChanged;
            _tcp.ListeningChanged -= OnTcpListeningChanged;
            _tcp.DataReceived -= OnTcpDataReceived;
            _tcp.ErrorOccurred -= SetStatus;
        }

        private void OnSerialConnectionChanged(bool connected) => OnConnectionChanged(_serial, connected);
        private void OnUdpConnectionChanged(bool connected) => OnConnectionChanged(_udp, connected);
        private void OnTcpConnectionChanged(bool connected) => OnConnectionChanged(_tcp, connected);
        private void OnSerialDataReceived(byte[] data) => OnDataReceived(_serial, data);
        private void OnUdpDataReceived(byte[] data) => OnDataReceived(_udp, data);
        private void OnTcpDataReceived(byte[] data) => OnDataReceived(_tcp, data);

        private void RunOnUi(Action action)
        {
            if (_isDisposed || _dispatcher.HasShutdownStarted || _dispatcher.HasShutdownFinished)
            {
                return;
            }

            if (_dispatcher.CheckAccess())
            {
                action();
            }
            else
            {
                _dispatcher.BeginInvoke(action);
            }
        }

        private void SetStatus(string message) => RunOnUi(() => StatusMessage = message);

        private void RefreshSerialPorts()
        {
            string? previous = SelectedPort;
            string[] ports = SerialCommunication.GetAvailablePorts();
            Array.Sort(ports);

            AvailablePorts.Clear();
            foreach (string port in ports)
            {
                AvailablePorts.Add(port);
            }

            if (!string.IsNullOrEmpty(previous) && ports.Contains(previous))
            {
                SelectedPort = previous;
            }
            else if (AvailablePorts.Count > 0)
            {
                SelectedPort = AvailablePorts[0];
            }
            else
            {
                SelectedPort = null;
            }
        }

        private async Task SwitchModeAsync(ICommunication newComm)
        {
            OnPropertyChanged(nameof(IsModbusTcpActive));

            if (ReferenceEquals(_activeComm, newComm))
            {
                return;
            }

            _autoSendTimer.Stop();

            if (_activeComm.IsConnected)
            {
                await _activeComm.DisconnectAsync();
            }
            if (_tcp.IsListening)
            {
                await _tcp.StopListenAsync();
            }

            _activeComm = newComm;
        }

        private void OnConnectionChanged(ICommunication comm, bool connected)
        {
            RunOnUi(() =>
            {
                Brush ledBrush = connected ? Brushes.LimeGreen : Brushes.Red;

                if (ReferenceEquals(comm, _serial))
                {
                    SerialLedBrush = ledBrush;
                    SerialOpenButtonText = connected ? "Close" : "Open";
                }
                else if (ReferenceEquals(comm, _udp))
                {
                    UdpLedBrush = ledBrush;
                    UdpConnectButtonText = connected ? "Disconnect" : "Connect";
                }
                else if (ReferenceEquals(comm, _tcp))
                {
                    TcpLedBrush = ledBrush;
                    TcpConnectButtonText = connected ? "Disconnect" : "Connect";
                }

                if (!connected && ReferenceEquals(comm, _activeComm))
                {
                    _autoSendTimer.Stop();
                }
            });
        }

        private void OnTcpListeningChanged(bool listening)
        {
            RunOnUi(() =>
            {
                TcpListenButtonText = listening ? "Stop" : "Listen";
                if (!_tcp.IsConnected)
                {
                    TcpLedBrush = listening ? Brushes.Yellow : Brushes.Red;
                }
            });
        }

        private void OnDataReceived(ICommunication comm, byte[] data)
        {
            RunOnUi(() =>
            {
                FlashRxLed();
                AppendLog("RX", FormatPayload(data), Brushes.Blue);

                if (ReferenceEquals(comm, _activeComm) &&
                    IsAutoSend &&
                    IsAutoSendReceived &&
                    _activeComm.IsConnected &&
                    !_isAutoSending)
                {
                    _ = AutoSendOnReceiveAsync();
                }
            });
        }

        private async Task AutoSendOnReceiveAsync()
        {
            _isAutoSending = true;
            try
            {
                await SendCurrentPayloadAsync();
            }
            finally
            {
                _isAutoSending = false;
            }
        }

        private async Task ToggleSerialAsync()
        {
            if (_serial.IsConnected)
            {
                await _serial.DisconnectAsync();
                return;
            }

            if (string.IsNullOrWhiteSpace(SelectedPort))
            {
                SerialLedBrush = Brushes.Red;
                StatusMessage = "사용 가능한 COM 포트를 선택하세요.";
                return;
            }

            _serial.PortName = SelectedPort;
            _serial.BaudRate = SelectedBaudRate;

            SerialLedBrush = Brushes.Yellow;
            if (!await _serial.ConnectAsync())
            {
                SerialLedBrush = Brushes.Red;
            }
        }

        private void OpenSerialSettings()
        {
            var result = RequestSerialSettings?.Invoke(_serial.DataBits, _serial.Parity, _serial.StopBits);
            if (result.HasValue)
            {
                _serial.DataBits = result.Value.DataBits;
                _serial.Parity = result.Value.Parity;
                _serial.StopBits = result.Value.StopBits;
            }
        }

        private void OpenModbusSettings()
        {
            RequestModbusSettings?.Invoke(ModbusUnitId, ModbusTimeoutMs);
        }

        private async Task ToggleUdpAsync()
        {
            if (_udp.IsConnected)
            {
                await _udp.DisconnectAsync();
                return;
            }

            if (!int.TryParse(UdpTxPort, out int txPort) || !int.TryParse(UdpRxPort, out int rxPort))
            {
                UdpLedBrush = Brushes.Red;
                StatusMessage = "UDP TX/RX 포트는 숫자로 입력하세요.";
                return;
            }

            _udp.RemoteIp = UdpRemoteIp;
            _udp.TxPort = txPort;
            _udp.RxPort = rxPort;

            UdpLedBrush = Brushes.Yellow;
            if (!await _udp.ConnectAsync())
            {
                UdpLedBrush = Brushes.Red;
            }
        }

        private async Task ToggleTcpConnectAsync()
        {
            if (_tcp.IsConnected)
            {
                await _tcp.DisconnectClientAsync();
                return;
            }

            if (!int.TryParse(TcpPort, out int port))
            {
                TcpLedBrush = Brushes.Red;
                StatusMessage = "TCP 포트는 숫자로 입력하세요.";
                return;
            }

            if (_tcp.IsListening)
            {
                await _tcp.StopListenAsync();
            }

            _tcp.RemoteIp = TcpRemoteIp;
            _tcp.Port = port;

            TcpLedBrush = Brushes.Yellow;
            if (!await _tcp.ConnectAsync())
            {
                TcpLedBrush = Brushes.Red;
            }
        }

        private async Task ToggleTcpListenAsync()
        {
            if (_tcp.IsListening)
            {
                await _tcp.StopListenAsync();
                return;
            }

            if (!int.TryParse(TcpPort, out int port))
            {
                TcpLedBrush = Brushes.Red;
                StatusMessage = "TCP 포트는 숫자로 입력하세요.";
                return;
            }

            if (_tcp.IsConnected)
            {
                await _tcp.DisconnectClientAsync();
            }

            _tcp.Port = port;
            TcpLedBrush = Brushes.Yellow;
            if (!await _tcp.StartListenAsync())
            {
                TcpLedBrush = Brushes.Red;
            }
        }

        private async Task SendAsync()
        {
            await SendCurrentPayloadAsync();
            SyncAutoSendTimer();
        }

        private async Task SendCurrentPayloadAsync()
        {
            if (!_activeComm.IsConnected)
            {
                StatusMessage = "먼저 통신을 연결하세요.";
                return;
            }

            if (!TryBuildSendBytes(out byte[] payload, out string? error))
            {
                StatusMessage = error ?? "전송 데이터 변환 실패";
                return;
            }

            if (payload.Length == 0)
            {
                return;
            }
            StatusMessage = string.Empty;

            if (IsModbusTcpActive)
            {
                _modbusTcp.Timeout = TimeSpan.FromMilliseconds(ModbusTimeoutMs);
                try
                {
                    await _modbusTcp.SendPduAsync(ModbusUnitId, payload, request => RunOnUi(() =>
                    {
                        FlashTxLed();
                        AppendLog("TX", FormatPayload(request), Brushes.Red);
                    }));
                }
                catch (TimeoutException)
                {
                    StatusMessage = $"Modbus 응답 타임아웃 ({ModbusTimeoutMs} ms)";
                }
                catch (Exception ex)
                {
                    StatusMessage = $"Modbus 오류: {ex.Message}";
                }
                return;
            }

            await _activeComm.SendAsync(payload);

            FlashTxLed();
            AppendLog("TX", FormatPayload(payload), Brushes.Red);
        }

        private void SyncAutoSendTimer()
        {
            if (IsAutoSend && IsAutoSendEverySec && _activeComm.IsConnected)
            {
                if (!int.TryParse(AutoSendInterval, out int seconds) || seconds < 1)
                {
                    seconds = 1;
                    AutoSendInterval = "1";
                }
                _autoSendTimer.Interval = TimeSpan.FromSeconds(seconds);
                _autoSendTimer.Start();
            }
            else
            {
                _autoSendTimer.Stop();
            }
        }

        private async void AutoSendTimer_Tick(object? sender, EventArgs e)
        {
            if (!_activeComm.IsConnected || !IsAutoSend || !IsAutoSendEverySec)
            {
                _autoSendTimer.Stop();
                return;
            }

            if (int.TryParse(AutoSendInterval, out int seconds) && seconds >= 1)
            {
                _autoSendTimer.Interval = TimeSpan.FromSeconds(seconds);
            }

            await SendCurrentPayloadAsync();
        }

        private void ClearLog()
        {
            LogCleared?.Invoke();
            StatusMessage = string.Empty;
        }

        private void AdjustNumber(object? parameter)
        {
            if (parameter is not string cmd)
            {
                return;
            }

            string[] parts = cmd.Split(':');
            if (parts.Length != 2 || !int.TryParse(parts[1], out int delta))
            {
                return;
            }

            switch (parts[0])
            {
                case nameof(AutoSendInterval):
                    AutoSendInterval = StepPositiveInt(AutoSendInterval, delta);
                    break;
                case nameof(HeaderLength):
                    HeaderLength = StepPositiveInt(HeaderLength, delta);
                    break;
                case nameof(DivisionLength):
                    DivisionLength = StepPositiveInt(DivisionLength, delta);
                    break;
                case nameof(MaxLineCount):
                    MaxLineCount = StepPositiveInt(MaxLineCount, delta);
                    break;
            }
        }

        private static string StepPositiveInt(string current, int delta)
        {
            if (!int.TryParse(current, out int value))
            {
                value = 1;
            }
            return Math.Max(1, value + delta).ToString();
        }

        private void FlashTxLed()
        {
            TxLedBrush = Brushes.Red;
            _txLedTimer.Stop();
            _txLedTimer.Start();
        }

        private void FlashRxLed()
        {
            RxLedBrush = Brushes.Blue;
            _rxLedTimer.Stop();
            _rxLedTimer.Start();
        }

        private bool TryBuildSendBytes(out byte[] payload, out string? error)
        {
            payload = Array.Empty<byte>();
            error = null;

            string input = SendText;
            if (string.IsNullOrEmpty(input))
            {
                error = "전송할 데이터를 입력하세요.";
                return false;
            }

            if (IsTxAscii)
            {
                if (IsCrLf)
                {
                    input += "\r\n\0";
                }
                payload = Encoding.ASCII.GetBytes(input);
                return true;
            }

            var tokens = input
                .Replace("0x", " ", StringComparison.OrdinalIgnoreCase)
                .Split(new[] { ' ', ',', '-', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries);

            if (tokens.Length == 0)
            {
                error = "전송할 데이터를 입력하세요.";
                return false;
            }

            var bytes = new List<byte>();
            foreach (string token in tokens)
            {
                if (IsHexString(token))
                {
                    // 홀수 길이 HEX는 앞에 '0'을 붙여 바이트 단위로 파싱 (예: "123" -> "0123" -> 01 23)
                    string normalized = token.Length % 2 == 1 ? "0" + token : token;
                    bytes.AddRange(ParseHexBytes(normalized));
                }
                else
                {
                    // HEX 문자가 아닌 문자열(영문 G~Z, 기호 등 포함)은 ASCII 코드 값으로 변환
                    bytes.AddRange(Encoding.ASCII.GetBytes(token));
                }
            }

            payload = bytes.ToArray();
            return true;
        }

        private static bool IsHexString(string token)
        {
            foreach (char c in token)
            {
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex)
                {
                    return false;
                }
            }
            return token.Length > 0;
        }

        private static byte[] ParseHexBytes(string evenHex)
        {
            var list = new byte[evenHex.Length / 2];
            for (int i = 0; i < evenHex.Length; i += 2)
            {
                list[i / 2] = Convert.ToByte(evenHex.Substring(i, 2), 16);
            }
            return list;
        }

        private string FormatPayload(byte[] data)
        {
            if (IsLogAscii)
            {
                var sb = new StringBuilder(data.Length);
                foreach (byte b in data)
                {
                    sb.Append(b >= 0x20 && b <= 0x7E ? (char)b : '.');
                }
                return sb.ToString();
            }

            int headerLen = IsHeaderLengthEnabled && int.TryParse(HeaderLength, out int h) && h > 0 ? h : 0;
            int divLen = IsDivisionLengthEnabled && int.TryParse(DivisionLength, out int d) && d > 0 ? d : 0;
            int lineWidth = IsMaxLineLengthEnabled && int.TryParse(MaxLineWidth, out int w) && w > 0 ? w : 0;
            int lineCount = IsMaxLineLengthEnabled && int.TryParse(MaxLineCount, out int c) && c > 0 ? c : 0;

            int maxBytes = (lineWidth > 0 && lineCount > 0) ? lineWidth * lineCount : data.Length;
            int count = Math.Min(data.Length, maxBytes);

            var hex = new StringBuilder();
            for (int i = 0; i < count; i++)
            {
                if (i > 0)
                {
                    if (lineWidth > 0 && i % lineWidth == 0)
                    {
                        hex.AppendLine();
                    }
                    else if (headerLen > 0 && i == headerLen)
                    {
                        hex.Append(" | ");
                    }
                    else if (divLen > 0 && (headerLen == 0 || i > headerLen) && ((i - headerLen) % divLen == 0))
                    {
                        hex.Append("  ");
                    }
                    else
                    {
                        hex.Append(' ');
                    }
                }
                hex.Append(data[i].ToString("X2"));
            }

            if (count < data.Length)
            {
                hex.Append($" ... (+{data.Length - count} bytes)");
            }

            return hex.ToString();
        }

        private void AppendLog(string tag, string message, Brush textBrush)
        {
            if (IsPause)
            {
                return;
            }

            var prefix = new StringBuilder();
            if (IsTimeTag)
            {
                prefix.Append($"[{DateTime.Now:HH:mm:ss.fff}] ");
            }
            if (IsTxRxTag)
            {
                prefix.Append($"[{tag}] ");
            }

            string fullLine = $"{prefix}{message}";
            LogEntryAdded?.Invoke(fullLine, textBrush);

            if (IsSaveLog && !string.IsNullOrEmpty(_logFilePath))
            {
                try
                {
                    File.AppendAllText(_logFilePath, fullLine + Environment.NewLine, Encoding.UTF8);
                }
                catch (Exception ex)
                {
                    StatusMessage = $"로그 저장 실패: {ex.Message}";
                }
            }
        }

        public void Dispose()
        {
            if (_isDisposed)
            {
                return;
            }
            _isDisposed = true;

            _autoSendTimer.Stop();
            _txLedTimer.Stop();
            _rxLedTimer.Stop();
            UnhookCommunicationEvents();

            _ = Task.Run(() =>
            {
                _serial.Dispose();
                _udp.Dispose();
                _tcp.Dispose();
            });
        }

        private void LogModbusTx(byte[] request)
        {
            RunOnUi(() =>
            {
                FlashTxLed();
                AppendLog("TX", FormatPayload(request), Brushes.Red);
            });
        }

        private async Task ModbusReadAsync()
        {
            if (!ushort.TryParse(ModbusStartAddress, out ushort startAddr) ||
                !ushort.TryParse(ModbusQuantity, out ushort qty) || qty < 1)
            {
                StatusMessage = "Start Addr와 Qty를 올바른 숫자로 입력하세요.";
                return;
            }
            try
            {
                switch (SelectedMasterAreaIndex)
                {
                    case 0: // Coil Outputs (FC01)
                        bool[] coils = await _modbusTcp.ReadCoilsAsync(ModbusUnitId, startAddr, qty, LogModbusTx);
                        MasterCoils.Clear();
                        for (int i = 0; i < coils.Length; i++)
                            MasterCoils.Add(new ModbusBitItem(startAddr + i, 1, coils[i]));
                        break;

                    case 1: // Digital Inputs (FC02)
                        bool[] inputs = await _modbusTcp.ReadDiscreteInputsAsync(ModbusUnitId, startAddr, qty, LogModbusTx);
                        MasterDiscreteInputs.Clear();
                        for (int i = 0; i < inputs.Length; i++)
                            MasterDiscreteInputs.Add(new ModbusBitItem(startAddr + i, 10001, inputs[i]));
                        break;

                    case 2: // Analogue Inputs (FC04)
                        ushort[] inputRegs = await _modbusTcp.ReadInputRegistersAsync(ModbusUnitId, startAddr, qty, LogModbusTx);
                        MasterInputRegisters.Clear();
                        for (int i = 0; i < inputRegs.Length; i++)
                            MasterInputRegisters.Add(new ModbusRegisterItem(startAddr + i, 30001, inputRegs[i]));
                        break;

                    case 3: // Holding Registers (FC03)
                        ushort[] holdingRegs = await _modbusTcp.ReadHoldingRegistersAsync(ModbusUnitId, startAddr, qty, LogModbusTx);
                        MasterHoldingRegisters.Clear();
                        for (int i = 0; i < holdingRegs.Length; i++)
                            MasterHoldingRegisters.Add(new ModbusRegisterItem(startAddr + i, 40001, holdingRegs[i]));
                        break;
                }
            }
            catch (TimeoutException)
            {
                StatusMessage = $"Modbus 응답 타임아웃 ({ModbusTimeoutMs} ms)";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Modbus 오류: {ex.Message}";
            }
        }
        private async Task ModbusWriteAsync()
        {
            if (!ushort.TryParse(ModbusStartAddress, out ushort startAddr))
            {
                StatusMessage = "Start Addr를 올바른 숫자로 입력하세요.";
                return;
            }

            StatusMessage = string.Empty;
            try
            {
                switch (SelectedMasterAreaIndex)
                {
                    case 0: // Coil Outputs (FC05 / FC15)
                        bool[] coilValues = MasterCoils.Select(x => x.IsOn).ToArray();
                        if (coilValues.Length == 0)
                        {
                            StatusMessage = "먼저 Read로 Coil 목록을 불러오세요.";
                            return;
                        }
                        if (coilValues.Length == 1)
                        {
                            await _modbusTcp.WriteSingleCoilsAsync(ModbusUnitId, startAddr, coilValues[0], LogModbusTx);
                        }
                        else
                        {
                            await _modbusTcp.WriteMultipleCoilsAsync(ModbusUnitId, startAddr, coilValues, LogModbusTx);
                        }
                        StatusMessage = $"Coil 쓰기 완료 ({coilValues.Length}개)";
                        break;

                    case 1: // Digital Inputs (읽기 전용)
                        StatusMessage = "Digital Inputs는 읽기 전용입니다.";
                        break;

                    case 2: // Analogue Inputs (읽기 전용)
                        StatusMessage = "Analogue Inputs는 읽기 전용입니다.";
                        break;

                    case 3: // Holding Registers (FC06 / FC16)
                        ushort[] regValues = MasterHoldingRegisters.Select(x => x.Value).ToArray();
                        if (regValues.Length == 0)
                        {
                            StatusMessage = "먼저 Read로 Holding Register 목록을 불러오세요.";
                            return;
                        }
                        if (regValues.Length == 1)
                        {
                            await _modbusTcp.WriteSingleHoldingRegisterAsync(ModbusUnitId, startAddr, regValues[0], LogModbusTx);
                        }
                        else
                        {
                            await _modbusTcp.WriteMultipleHoldingRegistersAsync(ModbusUnitId, startAddr, regValues, LogModbusTx);
                        }
                        StatusMessage = $"Holding Register 쓰기 완료 ({regValues.Length}개)";
                        break;
                }
            }
            catch (TimeoutException)
            {
                StatusMessage = $"Modbus 응답 타임아웃 ({ModbusTimeoutMs} ms)";
            }
            catch (Exception ex)
            {
                StatusMessage = $"Modbus 오류: {ex.Message}";
            }
        }
    }
}
