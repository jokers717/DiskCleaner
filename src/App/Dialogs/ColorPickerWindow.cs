using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace DiskCleaner.App
{
    public class ColorPickerWindow : Window
    {
        private readonly Slider _red;
        private readonly Slider _green;
        private readonly Slider _blue;
        private readonly TextBlock _redValue;
        private readonly TextBlock _greenValue;
        private readonly TextBlock _blueValue;
        private readonly TextBox _hexBox;
        private readonly TextBlock _hexStatus;
        private readonly Border _preview;
        private Color _current;
        private bool _updating;

        public Color SelectedColor
        {
            get { return _current; }
        }

        public ColorPickerWindow(Window owner, string title, Color initial)
        {
            Title = title;
            Width = 430;
            Height = 430;
            MinWidth = 430;
            MinHeight = 430;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = owner == null ? WindowStartupLocation.CenterScreen : WindowStartupLocation.CenterOwner;
            if (owner != null) Owner = owner;
            SetResourceReference(BackgroundProperty, "BgBrush");
            _current = initial;

            _red = CreateSlider();
            _green = CreateSlider();
            _blue = CreateSlider();
            _redValue = Ui.Text("0", 12, "TextBrush", true);
            _greenValue = Ui.Text("0", 12, "TextBrush", true);
            _blueValue = Ui.Text("0", 12, "TextBrush", true);
            _hexBox = new TextBox();
            _hexStatus = Ui.Text("请输入 #RRGGBB 或 #RGB 格式的颜色值。", 11.5, "MutedBrush", false);
            _preview = new Border();
            _preview.Height = 54;
            _preview.CornerRadius = new CornerRadius(10);
            _preview.BorderThickness = new Thickness(1);
            _preview.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
            _preview.Margin = new Thickness(0, 0, 0, 14);

            _red.ValueChanged += OnChannelChanged;
            _green.ValueChanged += OnChannelChanged;
            _blue.ValueChanged += OnChannelChanged;
            _hexBox.TextChanged += OnHexChanged;

            StackPanel root = new StackPanel();
            root.Margin = new Thickness(24, 22, 24, 20);
            TextBlock heading = Ui.Text(title, 19, "TextBrush", true);
            heading.Margin = new Thickness(0, 0, 0, 4);
            root.Children.Add(heading);
            TextBlock subtitle = Ui.Text("拖动滑块或输入十六进制值来选择颜色。", 12, "MutedBrush", false);
            subtitle.Margin = new Thickness(0, 0, 0, 16);
            root.Children.Add(subtitle);

            root.Children.Add(_preview);

            StackPanel hexRow = new StackPanel();
            hexRow.Orientation = Orientation.Horizontal;
            TextBlock hexLabel = Ui.Text("颜色值", 12.5, "TextBrush", true);
            hexLabel.Width = 62;
            hexLabel.VerticalAlignment = VerticalAlignment.Center;
            hexRow.Children.Add(hexLabel);
            _hexBox.Width = 116;
            _hexBox.MaxLength = 7;
            _hexBox.VerticalContentAlignment = VerticalAlignment.Center;
            _hexBox.Margin = new Thickness(0, 0, 0, 0);
            hexRow.Children.Add(_hexBox);
            root.Children.Add(hexRow);
            _hexStatus.Margin = new Thickness(62, 6, 0, 12);
            _hexStatus.TextWrapping = TextWrapping.Wrap;
            root.Children.Add(_hexStatus);

            root.Children.Add(BuildChannelRow("红", _red, _redValue));
            root.Children.Add(BuildChannelRow("绿", _green, _greenValue));
            root.Children.Add(BuildChannelRow("蓝", _blue, _blueValue));

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            buttons.Margin = new Thickness(0, 18, 0, 0);
            Button cancel = Ui.Button("取消", "SecondaryButton", delegate { DialogResult = false; });
            cancel.MinWidth = 86;
            cancel.IsCancel = true;
            buttons.Children.Add(cancel);
            Button ok = Ui.Button("确定", "PrimaryButton", OnOkClick);
            ok.MinWidth = 86;
            ok.Margin = new Thickness(10, 0, 0, 0);
            ok.IsDefault = true;
            buttons.Children.Add(ok);
            root.Children.Add(buttons);

            Content = root;
            SetColor(initial, true);
        }

        private static Slider CreateSlider()
        {
            Slider slider = new Slider();
            slider.Minimum = 0;
            slider.Maximum = 255;
            slider.SmallChange = 1;
            slider.LargeChange = 16;
            slider.TickFrequency = 1;
            slider.IsSnapToTickEnabled = true;
            slider.VerticalAlignment = VerticalAlignment.Center;
            slider.Margin = new Thickness(8, 0, 8, 0);
            return slider;
        }

        private FrameworkElement BuildChannelRow(string label, Slider slider, TextBlock valueText)
        {
            Grid row = new Grid();
            row.Margin = new Thickness(0, 5, 0, 5);
            row.ColumnDefinitions.Add(Ui.Column(new GridLength(32)));
            row.ColumnDefinitions.Add(Ui.Column(new GridLength(1, GridUnitType.Star)));
            row.ColumnDefinitions.Add(Ui.Column(new GridLength(38)));

            TextBlock labelBlock = Ui.Text(label, 12.5, "TextBrush", true);
            labelBlock.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(labelBlock);

            slider.HorizontalAlignment = HorizontalAlignment.Stretch;
            Grid.SetColumn(slider, 1);
            row.Children.Add(slider);

            valueText.HorizontalAlignment = HorizontalAlignment.Right;
            valueText.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(valueText, 2);
            row.Children.Add(valueText);
            return row;
        }

        private void OnChannelChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_updating) return;
            Color color = Color.FromRgb((byte)Math.Round(_red.Value), (byte)Math.Round(_green.Value), (byte)Math.Round(_blue.Value));
            SetColor(color, true);
        }

        private void OnHexChanged(object sender, TextChangedEventArgs e)
        {
            if (_updating) return;
            Color color;
            if (ThemeManager.TryParseHex(_hexBox.Text, out color))
            {
                _hexStatus.SetResourceReference(TextBlock.ForegroundProperty, "GreenBrush");
                _hexStatus.Text = "颜色值有效。";
                SetColor(color, false);
            }
            else
            {
                _hexStatus.SetResourceReference(TextBlock.ForegroundProperty, "RedBrush");
                _hexStatus.Text = "请输入 #RRGGBB 或 #RGB 格式的颜色值。";
            }
        }

        private void SetColor(Color color, bool updateTextBox)
        {
            _current = color;
            _updating = true;
            try
            {
                _red.Value = color.R;
                _green.Value = color.G;
                _blue.Value = color.B;
                _redValue.Text = color.R.ToString();
                _greenValue.Text = color.G.ToString();
                _blueValue.Text = color.B.ToString();
                _preview.Background = new SolidColorBrush(color);
                if (updateTextBox)
                {
                    _hexBox.Text = ThemeManager.ColorToHex(color);
                    _hexStatus.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
                    _hexStatus.Text = "请输入 #RRGGBB 或 #RGB 格式的颜色值。";
                }
            }
            finally
            {
                _updating = false;
            }
        }

        private void OnOkClick(object sender, RoutedEventArgs e)
        {
            Color color;
            if (!ThemeManager.TryParseHex(_hexBox.Text, out color))
            {
                _hexStatus.SetResourceReference(TextBlock.ForegroundProperty, "RedBrush");
                _hexStatus.Text = "颜色值格式不正确，请输入例如 #4D9EFF。";
                return;
            }
            _current = color;
            DialogResult = true;
        }

        public static bool Pick(Window owner, string title, Color initial, out Color selected)
        {
            ColorPickerWindow window = new ColorPickerWindow(owner, title, initial);
            bool? result = window.ShowDialog();
            if (result == true)
            {
                selected = window.SelectedColor;
                return true;
            }
            selected = initial;
            return false;
        }
    }
}
