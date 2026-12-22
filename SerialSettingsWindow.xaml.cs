using System.IO.Ports;
using System.Windows;

namespace DTools_WPF
{
    public partial class SerialSettingsWindow : Window
    {
        public int DataBits { get; private set; }
        public Parity Parity { get; private set; }
        public StopBits StopBits { get; private set; }

        public SerialSettingsWindow(int dataBits, Parity parity, StopBits stopBits)
        {
            InitializeComponent();

            cmbDataBits.ItemsSource = new[] { 5, 6, 7, 8 };
            cmbParity.ItemsSource = new[] { Parity.None, Parity.Odd, Parity.Even, Parity.Mark, Parity.Space };
            cmbStopBits.ItemsSource = new[] { StopBits.One, StopBits.OnePointFive, StopBits.Two };

            cmbDataBits.SelectedItem = dataBits;
            cmbParity.SelectedItem = parity;
            cmbStopBits.SelectedItem = stopBits;

            DataBits = dataBits;
            Parity = parity;
            StopBits = stopBits;
        }

        private void btnOk_Click(object sender, RoutedEventArgs e)
        {
            if (cmbDataBits.SelectedItem is int dataBits)
            {
                DataBits = dataBits;
            }
            if (cmbParity.SelectedItem is Parity parity)
            {
                Parity = parity;
            }
            if (cmbStopBits.SelectedItem is StopBits stopBits)
            {
                StopBits = stopBits;
            }

            DialogResult = true;
        }
    }
}
