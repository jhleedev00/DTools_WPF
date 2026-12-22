using System;
using System.IO.Ports;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using DTools_WPF.ViewModels;
using Microsoft.Win32;

namespace DTools_WPF
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;

        public MainWindow()
        {
            InitializeComponent();
            rtbLog.Document.Blocks.Clear();

            _viewModel = new MainViewModel
            {
                RequestSaveLogPath = ShowSaveLogDialog,
                RequestSerialSettings = ShowSerialSettingsDialog,
                RequestModbusSettings = ShowModbusSettingsDialog
            };
            _viewModel.LogEntryAdded += OnLogEntryAdded;
            _viewModel.LogCleared += OnLogCleared;

            DataContext = _viewModel; // VM프로퍼티를 DataContext에 연결 
            Closed += MainWindow_Closed;
        }

        private void cmbSerialPort_DropDownOpened(object sender, EventArgs e)
        {
            _viewModel.RefreshPortsCommand.Execute(null);
        }

        private void OnLogEntryAdded(string line, Brush textBrush)
        {
            var paragraph = new Paragraph { Margin = new Thickness(0, 1, 0, 1), Foreground = textBrush };
            paragraph.Inlines.Add(new Run(line));

            rtbLog.Document.Blocks.Add(paragraph);
            rtbLog.ScrollToEnd();
        }

        private void OnLogCleared()
        {
            rtbLog.Document.Blocks.Clear();
        }

        private string? ShowSaveLogDialog()
        {
            var dialog = new SaveFileDialog
            {
                Title = "Save Communication Log",
                Filter = "Text Files (*.txt)|*.txt|Log Files (*.log)|*.log|All Files (*.*)|*.*",
                DefaultExt = ".txt",
                FileName = $"DTools_Log_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
            };

            return dialog.ShowDialog(this) == true ? dialog.FileName : null;
        }

        private (int DataBits, Parity Parity, StopBits StopBits)? ShowSerialSettingsDialog(
            int dataBits, Parity parity, StopBits stopBits)
        {
            var dialog = new SerialSettingsWindow(dataBits, parity, stopBits)
            {
                Owner = this
            };

            return dialog.ShowDialog() == true
                ? (dialog.DataBits, dialog.Parity, dialog.StopBits)
                : null;
        }

        private (byte UnitId, int TimeoutMs)? ShowModbusSettingsDialog(byte unitId, int timeoutMs)
        {
            var dialog = new ModbusSettingsWindow(unitId, timeoutMs)
            {
                Owner = this
            };

            return dialog.ShowDialog() == true
                ? (dialog.UnitId, dialog.TimeoutMs)
                : null;
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            _viewModel.LogEntryAdded -= OnLogEntryAdded;
            _viewModel.LogCleared -= OnLogCleared;
            _viewModel.Dispose();
        }
    }
}
