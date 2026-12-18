using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DTools_WPF
{
    public partial class IpAddressBox : UserControl
    {
        public static readonly DependencyProperty TextProperty =
            DependencyProperty.Register(
                nameof(Text),
                typeof(string),
                typeof(IpAddressBox),
                new FrameworkPropertyMetadata(
                    "0.0.0.0",
                    FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                    OnTextPropertyChanged));

        public string Text
        {
            get => (string)GetValue(TextProperty);
            set => SetValue(TextProperty, value);
        }

        private readonly TextBox[] _parts;
        private bool _isUpdating;

        public IpAddressBox()
        {
            InitializeComponent();
            // 4개의 텍스트박스를 배열로 묶어 순서 제어를 단순화
            _parts = new[] { Part1, Part2, Part3, Part4 };
            ApplyIpText(Text);
        }

        private static void OnTextPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is IpAddressBox box && !box._isUpdating)
            {
                box.ApplyIpText(e.NewValue as string);
            }
        }

        private void ApplyIpText(string? ipText)
        {
            if (_parts == null) return;

            _isUpdating = true;
            try
            {
                string[] segments = (ipText ?? string.Empty).Split('.');
                for (int i = 0; i < _parts.Length; i++)
                {
                    string raw = i < segments.Length ? segments[i].Trim() : "0";
                    _parts[i].Text = ClampOctetString(raw);
                }
            }
            finally
            {
                _isUpdating = false;
            }
        }

        private void UpdateTextProperty()
        {
            if (_parts == null || _isUpdating) return;

            _isUpdating = true;
            try
            {
                string combined = string.Join(".", _parts.Select(p => string.IsNullOrEmpty(p.Text) ? "0" : p.Text));
                if (Text != combined)
                {
                    Text = combined;
                }
            }
            finally
            {
                _isUpdating = false;
            }
        }

        private static string ClampOctetString(string raw)
        {
            if (int.TryParse(raw, out int val))
            {
                if (val < 0) val = 0;
                if (val > 255) val = 255;
                return val.ToString();
            }
            return "0";
        }

        // 숫자만 입력되도록 제한
        private void Part_PreviewTextInput(object sender, TextCompositionEventArgs e)
        {
            e.Handled = string.IsNullOrEmpty(e.Text) || !e.Text.All(char.IsDigit);
        }

        // 마우스 클릭으로 처음 포커스를 얻을 때 전체 선택이 풀리지 않도록 처리
        private void Part_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (sender is TextBox currentBox && !currentBox.IsKeyboardFocusWithin)
            {
                currentBox.Focus();
                e.Handled = true;
            }
        }

        // 포커스를 얻으면 전체 선택하여 초기값 "0" 위에 바로 덮어쓸 수 있게 함
        private void Part_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (sender is TextBox currentBox)
            {
                currentBox.SelectAll();
            }
        }

        // 포커스를 잃을 때 빈 칸이면 "0"으로 복원하고 불필요한 선행 0 정리
        private void Part_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_parts == null || !(sender is TextBox currentBox)) return;

            _isUpdating = true;
            try
            {
                string normalized = ClampOctetString(currentBox.Text);
                if (currentBox.Text != normalized)
                {
                    currentBox.Text = normalized;
                }
            }
            finally
            {
                _isUpdating = false;
            }

            UpdateTextProperty();
        }

        // 붙여넣기 처리 (IP 전체 "192.168.0.1" 분배 및 비숫자 차단)
        private void Part_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            if (_parts == null || !(sender is TextBox currentBox)) return;

            if (!e.DataObject.GetDataPresent(DataFormats.UnicodeText))
            {
                e.CancelCommand();
                return;
            }

            string pasted = (e.DataObject.GetData(DataFormats.UnicodeText) as string)?.Trim() ?? string.Empty;
            if (string.IsNullOrEmpty(pasted))
            {
                e.CancelCommand();
                return;
            }

            if (pasted.Contains("."))
            {
                string[] segments = pasted.Split('.');
                if (segments.Length <= 4 && segments.All(s => int.TryParse(s.Trim(), out _)))
                {
                    int startIndex = segments.Length == 4 ? 0 : Array.IndexOf(_parts, currentBox);
                    if (startIndex >= 0)
                    {
                        _isUpdating = true;
                        try
                        {
                            for (int i = 0; i < segments.Length && startIndex + i < _parts.Length; i++)
                            {
                                _parts[startIndex + i].Text = ClampOctetString(segments[i].Trim());
                            }
                        }
                        finally
                        {
                            _isUpdating = false;
                        }
                        UpdateTextProperty();
                    }
                }
                e.CancelCommand();
                return;
            }

            if (!pasted.All(char.IsDigit))
            {
                e.CancelCommand();
            }
        }

        // 키보드 입력 처리 (. 이동, Backspace 한 글자씩 & 꾹 눌러 연속 삭제, 좌우 화살표 이동)
        private void Part_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_parts == null || !(sender is TextBox currentBox)) return;
            int index = Array.IndexOf(_parts, currentBox);
            if (index < 0) return;

            // 1. 마침표(.) 또는 숫자 패드의 소수점(.)을 눌렀을 때 다음 칸으로 이동
            if (e.Key == Key.OemPeriod || e.Key == Key.Decimal)
            {
                e.Handled = true; // '.' 문자가 실제로 입력되는 것은 차단
                if (index < _parts.Length - 1 && !string.IsNullOrEmpty(currentBox.Text))
                {
                    MoveFocusTo(_parts[index + 1], selectAll: true);
                }
                return;
            }

            // 2. Backspace 처리 (한 글자씩 지우다가 칸이 비면 앞 칸으로 넘어가서 계속 지움)
            if (e.Key == Key.Back)
            {
                // 현재 칸이 비어 있거나, 커서가 맨 앞(0)에 있고 선택된 영역이 없을 때
                if (currentBox.Text.Length == 0 || (currentBox.CaretIndex == 0 && currentBox.SelectionLength == 0))
                {
                    if (index > 0)
                    {
                        var prevBox = _parts[index - 1];
                        prevBox.Focus();
                        prevBox.CaretIndex = prevBox.Text.Length; // 앞 칸의 맨 끝으로 커서 이동

                        // 앞 칸에 글자가 남아 있다면 맨 끝 글자 1개를 즉시 지움 (꾹 누를 때 연속 삭제 핵심)
                        if (prevBox.Text.Length > 0)
                        {
                            prevBox.Text = prevBox.Text.Substring(0, prevBox.Text.Length - 1);
                            prevBox.CaretIndex = prevBox.Text.Length;
                        }
                        e.Handled = true;
                    }
                }
                // 현재 칸에 글자가 남아 있으면 e.Handled = false 그대로 두어 기본 동작으로 한 글자씩 삭제됨
                return;
            }

            // 3. 보너스: 좌/우 화살표 키로도 자연스럽게 칸 넘나들기 (선택 영역 없을 때만)
            if (e.Key == Key.Right && currentBox.SelectionLength == 0 && currentBox.CaretIndex == currentBox.Text.Length && index < _parts.Length - 1)
            {
                MoveFocusTo(_parts[index + 1], selectAll: false, caretAtEnd: false);
                e.Handled = true;
            }
            else if (e.Key == Key.Left && currentBox.SelectionLength == 0 && currentBox.CaretIndex == 0 && index > 0)
            {
                MoveFocusTo(_parts[index - 1], selectAll: false, caretAtEnd: true);
                e.Handled = true;
            }
        }

        // 3자리 입력 완료 시 자동으로 다음 칸 이동 및 255 초과 값 보정
        private void Part_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (_parts == null || _isUpdating || !(sender is TextBox currentBox)) return;
            int index = Array.IndexOf(_parts, currentBox);
            if (index < 0) return;

            // IP 옥텟 최대값(255) 초과 시 255로 자동 보정
            if (int.TryParse(currentBox.Text, out int val) && val > 255)
            {
                _isUpdating = true;
                try
                {
                    currentBox.Text = "255";
                    currentBox.CaretIndex = currentBox.Text.Length;
                }
                finally
                {
                    _isUpdating = false;
                }
            }

            UpdateTextProperty();

            // 3자리 숫자가 모두 채워지고 포커스가 현재 칸에 있다면 다음 칸으로 자동 이동
            if (currentBox.Text.Length == 3 && currentBox.IsFocused && index < _parts.Length - 1)
            {
                MoveFocusTo(_parts[index + 1], selectAll: true);
            }
        }

        private void MoveFocusTo(TextBox target, bool selectAll, bool caretAtEnd = true)
        {
            target.Focus();
            if (selectAll)
            {
                target.SelectAll();
            }
            else
            {
                target.CaretIndex = caretAtEnd ? target.Text.Length : 0;
            }
        }
    }
}
