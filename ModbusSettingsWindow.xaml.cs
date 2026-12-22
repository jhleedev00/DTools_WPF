using System.Windows;

namespace DTools_WPF
{
    public partial class ModbusSettingsWindow : Window
    {
        public byte UnitId { get; private set; }
        public int TimeoutMs { get; private set; }

        public ModbusSettingsWindow(byte unitId = 1, int timeoutMs = 2000)
        {
            InitializeComponent();

            UnitId = unitId;
            TimeoutMs = timeoutMs;

            txtUnitId.Text = unitId.ToString();
            txtTimeoutMs.Text = timeoutMs.ToString();
        }

        private void btnOk_Click(object sender, RoutedEventArgs e)
        {
            if (!byte.TryParse(txtUnitId.Text, out byte unitId))
            {
                MessageBox.Show(this, "Unit ID는 0~255 사이의 숫자로 입력하세요.", "입력 오류",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!int.TryParse(txtTimeoutMs.Text, out int timeoutMs) || timeoutMs < 100)
            {
                MessageBox.Show(this, "Timeout은 100 이상의 숫자(ms)로 입력하세요.", "입력 오류",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            UnitId = unitId;
            TimeoutMs = timeoutMs;
            DialogResult = true;
        }
    }
}
