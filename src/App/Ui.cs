using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DiskCleaner.App
{
    public static class Ui
    {
        private static readonly Dictionary<string, Brush> BrushCache = new Dictionary<string, Brush>(StringComparer.OrdinalIgnoreCase);

        public static T Res<T>(string key) where T : class
        {
            if (Application.Current == null) return null;
            return Application.Current.TryFindResource(key) as T;
        }

        public static Brush Brush(string key)
        {
            Brush brush = Res<Brush>(key);
            if (brush != null) return brush;
            return Brushes.Transparent;
        }

        public static Brush Hex(string hex)
        {
            if (string.IsNullOrWhiteSpace(hex)) return Brushes.Transparent;
            Brush cached;
            if (BrushCache.TryGetValue(hex, out cached)) return cached;
            try
            {
                BrushConverter converter = new BrushConverter();
                Brush brush = converter.ConvertFromString(hex) as Brush;
                if (brush != null)
                {
                    if (brush.CanFreeze) brush.Freeze();
                    BrushCache[hex] = brush;
                    return brush;
                }
            }
            catch
            {
            }
            return Brushes.Transparent;
        }

        public static Style Style(string key)
        {
            return Res<Style>(key);
        }

        public static void UseResource(FrameworkElement element, DependencyProperty property, string key)
        {
            if (element == null || string.IsNullOrEmpty(key)) return;
            element.SetResourceReference(property, key);
        }

        public static ImageSource AssetsImage(string fileName)
        {
            BitmapImage image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri("pack://application:,,,/Assets/" + fileName, UriKind.Absolute);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            image.Freeze();
            return image;
        }

        public static TextBlock Text(string text, double size, string brushKey, bool bold)
        {
            TextBlock block = new TextBlock();
            block.Text = text ?? string.Empty;
            block.FontSize = size;
            UseResource(block, TextBlock.ForegroundProperty, brushKey ?? "TextBrush");
            block.TextWrapping = TextWrapping.Wrap;
            if (bold) block.FontWeight = FontWeights.SemiBold;
            block.VerticalAlignment = VerticalAlignment.Center;
            return block;
        }

        public static TextBlock Text(string text, double size, string brushKey)
        {
            return Text(text, size, brushKey, false);
        }

        public static TextBlock Text(string text, double size)
        {
            return Text(text, size, "TextBrush", false);
        }

        public static TextBlock Glyph(string glyph, double size, string brushKey)
        {
            TextBlock block = new TextBlock();
            block.Text = glyph ?? string.Empty;
            block.FontFamily = new FontFamily("Segoe MDL2 Assets");
            block.FontSize = size;
            UseResource(block, TextBlock.ForegroundProperty, brushKey ?? "AccentBrush");
            block.VerticalAlignment = VerticalAlignment.Center;
            block.HorizontalAlignment = HorizontalAlignment.Center;
            return block;
        }

        public static StackPanel PageHeader(string title, string subtitle)
        {
            StackPanel panel = new StackPanel();
            panel.Margin = new Thickness(0, 0, 0, 18);
            panel.Children.Add(Text(title, 25, "TextBrush", true));
            if (!string.IsNullOrEmpty(subtitle))
            {
                TextBlock sub = Text(subtitle, 13, "MutedBrush", false);
                sub.Margin = new Thickness(0, 7, 0, 0);
                sub.LineHeight = 21;
                panel.Children.Add(sub);
            }
            return panel;
        }

        public static StackPanel SectionHeader(string title, string subtitle)
        {
            StackPanel panel = new StackPanel();
            panel.Margin = new Thickness(0, 0, 0, 10);
            panel.Children.Add(Text(title, 15, "TextBrush", true));
            if (!string.IsNullOrEmpty(subtitle))
            {
                TextBlock sub = Text(subtitle, 12, "MutedBrush", false);
                sub.Margin = new Thickness(0, 4, 0, 0);
                panel.Children.Add(sub);
            }
            return panel;
        }

        public static Border Card(UIElement child, double padding)
        {
            Border border = new Border();
            Style style = Style("CardBorder");
            if (style != null) border.Style = style;
            border.Padding = new Thickness(padding);
            border.Child = child;
            return border;
        }

        public static Border Badge(string text, string backgroundKey, string foregroundKey)
        {
            Border border = new Border();
            UseResource(border, Border.BackgroundProperty, backgroundKey);
            border.CornerRadius = new CornerRadius(6);
            border.Padding = new Thickness(7, 2, 7, 2);
            border.VerticalAlignment = VerticalAlignment.Center;
            Border badge = border;
            TextBlock label = new TextBlock();
            label.Text = text ?? string.Empty;
            label.FontSize = 11;
            UseResource(label, TextBlock.ForegroundProperty, foregroundKey);
            label.VerticalAlignment = VerticalAlignment.Center;
            badge.Child = label;
            return badge;
        }

        public static Button Button(string text, string styleKey, RoutedEventHandler click)
        {
            Button button = new Button();
            button.Content = text;
            Style style = Style(styleKey);
            if (style != null) button.Style = style;
            if (click != null) button.Click += click;
            return button;
        }

        public static Button Link(string text, RoutedEventHandler click)
        {
            Button button = new Button();
            button.Content = text;
            Style style = Style("LinkButton");
            if (style != null) button.Style = style;
            if (click != null) button.Click += click;
            return button;
        }

        public static StackPanel Stack()
        {
            return new StackPanel();
        }

        public static StackPanel Stack(params UIElement[] children)
        {
            StackPanel panel = new StackPanel();
            if (children != null)
            {
                for (int i = 0; i < children.Length; i++)
                {
                    if (children[i] != null) panel.Children.Add(children[i]);
                }
            }
            return panel;
        }

        public static WrapPanel Wrap()
        {
            return new WrapPanel();
        }

        public static ScrollViewer Scroll(UIElement content)
        {
            ScrollViewer viewer = new ScrollViewer();
            viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            viewer.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            viewer.Content = content;
            viewer.CanContentScroll = false;
            viewer.Focusable = false;
            return viewer;
        }

        public static ColumnDefinition Column(GridLength width)
        {
            ColumnDefinition column = new ColumnDefinition();
            column.Width = width;
            return column;
        }

        public static RowDefinition Row(GridLength height)
        {
            RowDefinition row = new RowDefinition();
            row.Height = height;
            return row;
        }

        public static DataGridTemplateColumn CheckColumn(string header, string bindingPath, double width, RoutedEventHandler click, string enabledPath)
        {
            FrameworkElementFactory factory = new FrameworkElementFactory(typeof(CheckBox));
            Binding binding = new Binding(bindingPath);
            binding.Mode = BindingMode.TwoWay;
            binding.UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged;
            factory.SetBinding(ToggleButton.IsCheckedProperty, binding);
            factory.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            factory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            if (!string.IsNullOrEmpty(enabledPath))
            {
                factory.SetBinding(UIElement.IsEnabledProperty, new Binding(enabledPath));
            }
            if (click != null) factory.AddHandler(ButtonBase.ClickEvent, click);
            DataTemplate template = new DataTemplate();
            template.VisualTree = factory;
            DataGridTemplateColumn column = new DataGridTemplateColumn();
            column.Header = header;
            column.CellTemplate = template;
            column.Width = new DataGridLength(width);
            return column;
        }

        public static DataGridTemplateColumn LinkColumn(string header, string text, double width, RoutedEventHandler click)
        {
            FrameworkElementFactory factory = new FrameworkElementFactory(typeof(Button));
            factory.SetValue(ContentControl.ContentProperty, text);
            factory.SetResourceReference(FrameworkElement.StyleProperty, "LinkButton");
            factory.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            factory.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            if (click != null) factory.AddHandler(ButtonBase.ClickEvent, click);
            DataTemplate template = new DataTemplate();
            template.VisualTree = factory;
            DataGridTemplateColumn column = new DataGridTemplateColumn();
            column.Header = header;
            column.CellTemplate = template;
            column.Width = new DataGridLength(width);
            return column;
        }

        public static DataGridTextColumn TextColumn(string header, string bindingPath, DataGridLength width, bool trim, bool bold, string brushKey)
        {
            DataGridTextColumn column = new DataGridTextColumn();
            column.Header = header;
            column.Binding = new Binding(bindingPath);
            column.Width = width;
            Style style = new Style(typeof(TextBlock));
            style.Setters.Add(new Setter(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, trim ? TextTrimming.CharacterEllipsis : TextTrimming.None));
            if (trim)
            {
                style.Setters.Add(new Setter(FrameworkElement.ToolTipProperty, new Binding(bindingPath)));
            }
            if (bold) style.Setters.Add(new Setter(TextBlock.FontWeightProperty, FontWeights.SemiBold));
            if (!string.IsNullOrEmpty(brushKey)) style.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension(brushKey)));
            column.ElementStyle = style;
            return column;
        }

        public static DataGridTextColumn TextColumn(string header, string bindingPath, double width, bool trim)
        {
            return TextColumn(header, bindingPath, new DataGridLength(width), trim, false, null);
        }

        public static DataGridTemplateColumn IconTextColumn(string header, string textPath, string iconPath,
            DataGridLength width, bool trim, bool bold, string brushKey)
        {
            Binding iconBinding = new Binding(iconPath);
            iconBinding.Converter = new FileIconConverter();
            return BuildIconTextColumn(header, textPath, iconBinding, width, trim, bold, brushKey);
        }

        public static DataGridTemplateColumn AppIconTextColumn(string header, string textPath,
            DataGridLength width, bool trim, bool bold, string brushKey)
        {
            Binding iconBinding = new Binding(".");
            iconBinding.Converter = new AppIconConverter();
            return BuildIconTextColumn(header, textPath, iconBinding, width, trim, bold, brushKey);
        }

        private static DataGridTemplateColumn BuildIconTextColumn(string header, string textPath, Binding iconBinding,
            DataGridLength width, bool trim, bool bold, string brushKey)
        {
            FrameworkElementFactory panel = new FrameworkElementFactory(typeof(DockPanel));
            panel.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

            FrameworkElementFactory image = new FrameworkElementFactory(typeof(Image));
            image.SetValue(FrameworkElement.WidthProperty, 18.0);
            image.SetValue(FrameworkElement.HeightProperty, 18.0);
            image.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
            image.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            image.SetValue(DockPanel.DockProperty, Dock.Left);
            image.SetBinding(Image.SourceProperty, iconBinding);
            panel.AppendChild(image);

            FrameworkElementFactory text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding(textPath));
            text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            if (trim)
            {
                text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
                text.SetBinding(FrameworkElement.ToolTipProperty, new Binding(textPath));
            }
            if (bold) text.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            if (!string.IsNullOrEmpty(brushKey)) text.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            panel.AppendChild(text);

            DataTemplate template = new DataTemplate();
            template.VisualTree = panel;
            DataGridTemplateColumn column = new DataGridTemplateColumn();
            column.Header = header;
            column.CellTemplate = template;
            column.Width = width;
            return column;
        }
    }
}
