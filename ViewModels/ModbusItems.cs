using System;
using System.Collections.Generic;
using System.Text;

namespace DTools_WPF.ViewModels
{
    // Coil (0x) / Digital Input (1x) 1줄용
    public class ModbusBitItem : ViewModelBase
    {
        public int Address { get; }
        public string PlcAddress { get; } // 예: "00001" 또는 "10001"

        private bool _isOn;
        public bool IsOn
        {
            get => _isOn;
            set => SetProperty(ref _isOn, value);
        }

        public ModbusBitItem(int address, int baseAddress, bool isOn = false)
        {
            Address = address;
            PlcAddress = (baseAddress + address).ToString("D5");
            _isOn = isOn;
        }
    }

    // Input Register (3x) / Holding Register (4x) 1줄용
    public class ModbusRegisterItem : ViewModelBase
    {
        public int Address { get; }
        public string PlcAddress { get; } // 예: "30001" 또는 "40001"

        private ushort _value;
        public ushort Value
        {
            get => _value;
            set
            {
                if (SetProperty(ref _value, value))
                {
                    OnPropertyChanged(nameof(DecValue));
                    OnPropertyChanged(nameof(HexValue));
                }
            }
        }

        public string DecValue
        {
            get => _value.ToString();
            set
            {
                if (ushort.TryParse(value, out ushort parsed))
                {
                    Value = parsed;
                }
            }
        }

        public string HexValue => $"0x{_value:X4}";

        public ModbusRegisterItem(int address, int baseAddress, ushort value = 0)
        {
            Address = address;
            PlcAddress = (baseAddress + address).ToString("D5");
            _value = value;
        }
    }
}
