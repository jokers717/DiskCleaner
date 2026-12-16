using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DiskCleaner.App
{
    public enum AppTheme
    {
        Black,
        White,
        Blue,
        Red,
        Custom
    }

    public sealed class ThemePalette
    {
        public AppTheme Theme;
        public string DisplayName;
        public bool IsDark;
        public Color Bg;
        public Color Surface;
        public Color Card;
        public Color CardHover;
        public Color Border;
        public Color Text;
        public Color Muted;
        public Color Accent;
        public Color AccentDark;
        public Color AccentText;
        public Color Green;
        public Color Yellow;
        public Color Red;
        public Color Track;
        public Color InputBg;
        public Color Hover;
        public Color Selected;
        public Color SecondaryBg;
        public Color SecondaryBorder;
        public Color DangerBg;
        public Color DangerBorder;
        public Color DangerText;
        public Color LinkHover;
        public Color ToolTipBg;
        public Color ScrollThumb;
        public Color ScrollThumbHover;
        public Color ScrollThumbDrag;
        public Color CheckBg;
        public Color CheckBorder;
        public Color GridHeader;
        public Color RowHover;
        public Color RowSelected;
        public Color SafeBadgeBg;
        public Color ConfirmBadgeBg;
    }

    public static class ThemeManager
    {
        public static event EventHandler ThemeChanged;
        public static ThemePalette Current { get; private set; }

        public static bool IsDark
        {
            get { return Current != null && Current.IsDark; }
        }

        public static string DisplayName
        {
            get { return Current == null ? "黑色" : Current.DisplayName; }
        }

        public static void Apply()
        {
            if (Application.Current == null) return;
            ThemePalette palette = ResolvePalette();
            Current = palette;
            ApplyResources(palette);

            EventHandler handler = ThemeChanged;
            if (handler != null) handler(null, EventArgs.Empty);

            for (int i = 0; i < Application.Current.Windows.Count; i++)
            {
                Window window = Application.Current.Windows[i] as Window;
                if (window != null) WindowTheme.ApplyTitleBar(window);
            }
        }

        public static ThemePalette ResolvePalette()
        {
            switch (AppSettings.Theme)
            {
                case AppTheme.White:
                    return CreateWhite();
                case AppTheme.Blue:
                    return CreateBlue();
                case AppTheme.Red:
                    return CreateRed();
                case AppTheme.Custom:
                    return CreateCustom();
                default:
                    return CreateBlack();
            }
        }

        private static void ApplyResources(ThemePalette p)
        {
            Set("BgBrush", p.Bg);
            Set("SurfaceBrush", p.Surface);
            Set("CardBrush", p.Card);
            Set("CardHoverBrush", p.CardHover);
            Set("BorderBrush", p.Border);
            Set("TextBrush", p.Text);
            Set("MutedBrush", p.Muted);
            Set("AccentBrush", p.Accent);
            Set("AccentDarkBrush", p.AccentDark);
            Set("AccentTextBrush", p.AccentText);
            Set("GreenBrush", p.Green);
            Set("YellowBrush", p.Yellow);
            Set("RedBrush", p.Red);
            Set("TrackBrush", p.Track);
            Set("InputBgBrush", p.InputBg);
            Set("HoverBrush", p.Hover);
            Set("SelectedBrush", p.Selected);
            Set("SecondaryBgBrush", p.SecondaryBg);
            Set("SecondaryBorderBrush", p.SecondaryBorder);
            Set("DangerBgBrush", p.DangerBg);
            Set("DangerBorderBrush", p.DangerBorder);
            Set("DangerTextBrush", p.DangerText);
            Set("LinkHoverBrush", p.LinkHover);
            Set("ToolTipBgBrush", p.ToolTipBg);
            Set("ScrollThumbBrush", p.ScrollThumb);
            Set("ScrollThumbHoverBrush", p.ScrollThumbHover);
            Set("ScrollThumbDragBrush", p.ScrollThumbDrag);
            Set("CheckBgBrush", p.CheckBg);
            Set("CheckBorderBrush", p.CheckBorder);
            Set("GridHeaderBrush", p.GridHeader);
            Set("RowHoverBrush", p.RowHover);
            Set("RowSelectedBrush", p.RowSelected);
            Set("SafeBadgeBgBrush", p.SafeBadgeBg);
            Set("ConfirmBadgeBgBrush", p.ConfirmBadgeBg);
        }

        private static void Set(string key, Color color)
        {
            Application.Current.Resources[key] = new SolidColorBrush(color);
        }

        private static ThemePalette CreateBlack()
        {
            return new ThemePalette
            {
                Theme = AppTheme.Black,
                DisplayName = "黑色",
                IsDark = true,
                Bg = Hex("#0E1218"),
                Surface = Hex("#121820"),
                Card = Hex("#18202A"),
                CardHover = Hex("#202B39"),
                Border = Hex("#2A3545"),
                Text = Hex("#EEF3FA"),
                Muted = Hex("#96A6BA"),
                Accent = Hex("#4D9EFF"),
                AccentDark = Hex("#2E6FD0"),
                AccentText = Hex("#FFFFFF"),
                Green = Hex("#39C98A"),
                Yellow = Hex("#E4B44A"),
                Red = Hex("#F06464"),
                Track = Hex("#263140"),
                InputBg = Hex("#0F151C"),
                Hover = Hex("#1A2432"),
                Selected = Hex("#1D3554"),
                SecondaryBg = Hex("#202A37"),
                SecondaryBorder = Hex("#344256"),
                DangerBg = Hex("#3A2024"),
                DangerBorder = Hex("#6A3338"),
                DangerText = Hex("#FFB4AE"),
                LinkHover = Hex("#8DC1FF"),
                ToolTipBg = Hex("#1A2534"),
                ScrollThumb = Hex("#34465C"),
                ScrollThumbHover = Hex("#4E6888"),
                ScrollThumbDrag = Hex("#6D8CB2"),
                CheckBg = Hex("#10161E"),
                CheckBorder = Hex("#425166"),
                GridHeader = Hex("#121821"),
                RowHover = Hex("#1C2735"),
                RowSelected = Hex("#1B2C42"),
                SafeBadgeBg = Hex("#16362B"),
                ConfirmBadgeBg = Hex("#3A2E18")
            };
        }

        private static ThemePalette CreateWhite()
        {
            return new ThemePalette
            {
                Theme = AppTheme.White,
                DisplayName = "白色",
                IsDark = false,
                Bg = Hex("#F3F5F9"),
                Surface = Hex("#FFFFFF"),
                Card = Hex("#FFFFFF"),
                CardHover = Hex("#F1F5FA"),
                Border = Hex("#D5DEE9"),
                Text = Hex("#1E2733"),
                Muted = Hex("#5D6B7C"),
                Accent = Hex("#2F74D0"),
                AccentDark = Hex("#235CA8"),
                AccentText = Hex("#FFFFFF"),
                Green = Hex("#1E8E5A"),
                Yellow = Hex("#B37A10"),
                Red = Hex("#C93D3D"),
                Track = Hex("#DCE4EE"),
                InputBg = Hex("#FFFFFF"),
                Hover = Hex("#E8EEF6"),
                Selected = Hex("#DCE8F8"),
                SecondaryBg = Hex("#EFF3F8"),
                SecondaryBorder = Hex("#C8D3E1"),
                DangerBg = Hex("#FBEAEA"),
                DangerBorder = Hex("#E1B0B0"),
                DangerText = Hex("#A12B2B"),
                LinkHover = Hex("#1C5BA8"),
                ToolTipBg = Hex("#FFFFFF"),
                ScrollThumb = Hex("#B7C4D5"),
                ScrollThumbHover = Hex("#91A3B9"),
                ScrollThumbDrag = Hex("#6E829C"),
                CheckBg = Hex("#FFFFFF"),
                CheckBorder = Hex("#95A6BA"),
                GridHeader = Hex("#EDF2F8"),
                RowHover = Hex("#F2F6FB"),
                RowSelected = Hex("#E0ECFA"),
                SafeBadgeBg = Hex("#DEF4E9"),
                ConfirmBadgeBg = Hex("#FBEDD0")
            };
        }

        private static ThemePalette CreateBlue()
        {
            return new ThemePalette
            {
                Theme = AppTheme.Blue,
                DisplayName = "蓝色",
                IsDark = true,
                Bg = Hex("#071321"),
                Surface = Hex("#0B1B2F"),
                Card = Hex("#10263F"),
                CardHover = Hex("#16324F"),
                Border = Hex("#244464"),
                Text = Hex("#EEF6FF"),
                Muted = Hex("#9CB7D4"),
                Accent = Hex("#3D9BFF"),
                AccentDark = Hex("#2676CF"),
                AccentText = Hex("#FFFFFF"),
                Green = Hex("#3FD19A"),
                Yellow = Hex("#E9BC55"),
                Red = Hex("#FF7272"),
                Track = Hex("#1F3854"),
                InputBg = Hex("#091A2D"),
                Hover = Hex("#102B46"),
                Selected = Hex("#153F65"),
                SecondaryBg = Hex("#143150"),
                SecondaryBorder = Hex("#275076"),
                DangerBg = Hex("#3A1E26"),
                DangerBorder = Hex("#6A3541"),
                DangerText = Hex("#FFC0BE"),
                LinkHover = Hex("#8DC8FF"),
                ToolTipBg = Hex("#0F2740"),
                ScrollThumb = Hex("#2E5278"),
                ScrollThumbHover = Hex("#4275A7"),
                ScrollThumbDrag = Hex("#5D97CE"),
                CheckBg = Hex("#0A1D31"),
                CheckBorder = Hex("#3B638B"),
                GridHeader = Hex("#0C2138"),
                RowHover = Hex("#112D49"),
                RowSelected = Hex("#164164"),
                SafeBadgeBg = Hex("#123A32"),
                ConfirmBadgeBg = Hex("#3D3118")
            };
        }

        private static ThemePalette CreateRed()
        {
            return new ThemePalette
            {
                Theme = AppTheme.Red,
                DisplayName = "红色",
                IsDark = true,
                Bg = Hex("#1A0B0D"),
                Surface = Hex("#240F12"),
                Card = Hex("#2E1418"),
                CardHover = Hex("#3A1A1F"),
                Border = Hex("#572A31"),
                Text = Hex("#FFF2F2"),
                Muted = Hex("#D4A6AA"),
                Accent = Hex("#FF6060"),
                AccentDark = Hex("#C53E42"),
                AccentText = Hex("#FFFFFF"),
                Green = Hex("#5AD29A"),
                Yellow = Hex("#EBC15A"),
                Red = Hex("#FF8080"),
                Track = Hex("#3B1D22"),
                InputBg = Hex("#160A0C"),
                Hover = Hex("#32161A"),
                Selected = Hex("#4A1D22"),
                SecondaryBg = Hex("#3B1D22"),
                SecondaryBorder = Hex("#66353C"),
                DangerBg = Hex("#4D1C22"),
                DangerBorder = Hex("#8B3A42"),
                DangerText = Hex("#FFC1BE"),
                LinkHover = Hex("#FF9A9A"),
                ToolTipBg = Hex("#2B1215"),
                ScrollThumb = Hex("#6B3B42"),
                ScrollThumbHover = Hex("#92555E"),
                ScrollThumbDrag = Hex("#B5747D"),
                CheckBg = Hex("#1B0D0F"),
                CheckBorder = Hex("#7B464E"),
                GridHeader = Hex("#200D10"),
                RowHover = Hex("#35161B"),
                RowSelected = Hex("#4A1D22"),
                SafeBadgeBg = Hex("#1D3B30"),
                ConfirmBadgeBg = Hex("#4A3718")
            };
        }

        private static ThemePalette CreateCustom()
        {
            Color bg;
            if (!TryParseHex(AppSettings.ThemeBackgroundColor, out bg)) bg = Hex("#0E1218");
            Color accent;
            if (!TryParseHex(AppSettings.ThemeAccentColor, out accent)) accent = Hex("#4D9EFF");

            bool dark = Luminance(bg) < 0.45;
            ThemePalette p = new ThemePalette();
            p.Theme = AppTheme.Custom;
            p.DisplayName = "自定义";
            p.IsDark = dark;
            p.Bg = bg;
            p.Accent = accent;
            p.AccentDark = dark ? Darken(accent, 0.25) : Darken(accent, 0.22);
            p.AccentText = ContrastText(accent);
            p.Green = dark ? Hex("#39C98A") : Hex("#1E8E5A");
            p.Yellow = dark ? Hex("#E4B44A") : Hex("#B37A10");
            p.Red = dark ? Hex("#F06464") : Hex("#C93D3D");

            if (dark)
            {
                p.Surface = Mix(bg, Colors.White, 0.045);
                p.Card = Mix(bg, Colors.White, 0.09);
                p.CardHover = Mix(bg, Colors.White, 0.15);
                p.Border = Mix(bg, Colors.White, 0.22);
                p.Text = Hex("#EEF3FA");
                p.InputBg = Mix(bg, Colors.Black, 0.20);
                p.Hover = Mix(p.Surface, Colors.White, 0.06);
                p.Selected = Mix(p.Surface, accent, 0.30);
                p.SecondaryBg = Mix(p.Surface, Colors.White, 0.05);
                p.SecondaryBorder = Mix(p.Border, Colors.White, 0.08);
                p.DangerBg = Hex("#3A2024");
                p.DangerBorder = Hex("#6A3338");
                p.DangerText = Hex("#FFB4AE");
                p.LinkHover = Lighten(accent, 0.22);
                p.ToolTipBg = Mix(p.Card, Colors.White, 0.05);
                p.ScrollThumb = Mix(p.Surface, Colors.White, 0.24);
                p.ScrollThumbHover = Mix(p.Surface, Colors.White, 0.36);
                p.ScrollThumbDrag = Mix(p.Surface, Colors.White, 0.48);
                p.CheckBg = p.InputBg;
                p.CheckBorder = Mix(p.Border, Colors.White, 0.18);
                p.GridHeader = p.Surface;
                p.SafeBadgeBg = Hex("#16362B");
                p.ConfirmBadgeBg = Hex("#3A2E18");
            }
            else
            {
                p.Surface = Mix(bg, Colors.White, 0.70);
                p.Card = Mix(bg, Colors.White, 0.92);
                p.CardHover = Mix(bg, Colors.White, 0.55);
                p.Border = Mix(bg, Colors.Black, 0.16);
                p.Text = Hex("#1E2733");
                p.InputBg = Mix(bg, Colors.White, 0.88);
                p.Hover = Mix(bg, Colors.White, 0.58);
                p.Selected = Mix(p.Surface, accent, 0.20);
                p.SecondaryBg = Mix(bg, Colors.White, 0.55);
                p.SecondaryBorder = Mix(bg, Colors.Black, 0.22);
                p.DangerBg = Hex("#FBEAEA");
                p.DangerBorder = Hex("#E1B0B0");
                p.DangerText = Hex("#A12B2B");
                p.LinkHover = Darken(accent, 0.22);
                p.ToolTipBg = p.Card;
                p.ScrollThumb = Mix(bg, Colors.Black, 0.25);
                p.ScrollThumbHover = Mix(bg, Colors.Black, 0.35);
                p.ScrollThumbDrag = Mix(bg, Colors.Black, 0.45);
                p.CheckBg = p.InputBg;
                p.CheckBorder = Mix(bg, Colors.Black, 0.32);
                p.GridHeader = p.Surface;
                p.SafeBadgeBg = Hex("#DEF4E9");
                p.ConfirmBadgeBg = Hex("#FBEDD0");
            }

            p.Muted = Mix(p.Text, p.Bg, 0.38);
            p.Track = dark ? Mix(bg, Colors.White, 0.14) : Mix(bg, Colors.Black, 0.10);
            p.RowHover = p.Hover;
            p.RowSelected = p.Selected;
            return p;
        }

        public static bool TryParseHex(string text, out Color color)
        {
            color = Colors.Transparent;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string value = text.Trim();
            if (value.StartsWith("#")) value = value.Substring(1);
            if (value.Length == 3)
            {
                value = new string(new char[] { value[0], value[0], value[1], value[1], value[2], value[2] });
            }
            if (value.Length != 6) return false;
            int r, g, b;
            if (!int.TryParse(value.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r)) return false;
            if (!int.TryParse(value.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out g)) return false;
            if (!int.TryParse(value.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out b)) return false;
            color = Color.FromRgb((byte)r, (byte)g, (byte)b);
            return true;
        }

        public static string ColorToHex(Color color)
        {
            return string.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B);
        }

        public static Color Hex(string value)
        {
            Color color;
            if (TryParseHex(value, out color)) return color;
            return Colors.Transparent;
        }

        public static Color WithAlpha(Color color, double alpha)
        {
            if (alpha < 0) alpha = 0;
            if (alpha > 1) alpha = 1;
            return Color.FromArgb((byte)Math.Round(alpha * 255), color.R, color.G, color.B);
        }

        public static SolidColorBrush CreateSurfaceBrush(double opacity)
        {
            if (Current == null) return Brushes.Transparent;
            return new SolidColorBrush(WithAlpha(Current.Surface, opacity));
        }

        public static SolidColorBrush CreateOverlayBrush(double opacity)
        {
            if (Current == null) return Brushes.Transparent;
            return new SolidColorBrush(WithAlpha(Current.Bg, opacity));
        }

        public static bool TryLoadBackgroundImage(string path, out ImageSource source, out string error)
        {
            source = null;
            error = null;
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    error = "背景图片文件不存在。";
                    return false;
                }
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                image.EndInit();
                image.Freeze();
                source = image;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static string BackgroundImageDirectory
        {
            get
            {
                string settingsDirectory = null;
                try
                {
                    settingsDirectory = Path.GetDirectoryName(AppSettings.FilePath);
                }
                catch
                {
                }
                if (string.IsNullOrEmpty(settingsDirectory))
                {
                    settingsDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DiskCleaner");
                }
                return Path.Combine(settingsDirectory, "ThemeImages");
            }
        }

        public static bool ImportBackgroundImage(string sourcePath, out string storedPath, out string error)
        {
            storedPath = null;
            error = null;
            try
            {
                if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
                {
                    error = "找不到所选图片文件。";
                    return false;
                }
                string extension = (Path.GetExtension(sourcePath) ?? string.Empty).ToLowerInvariant();
                if (extension != ".png" && extension != ".jpg" && extension != ".jpeg" && extension != ".bmp" && extension != ".gif")
                {
                    error = "仅支持 PNG、JPG、JPEG、BMP 和 GIF 图片。";
                    return false;
                }
                ImageSource test;
                string loadError;
                if (!TryLoadBackgroundImage(sourcePath, out test, out loadError))
                {
                    error = "无法读取所选图片：" + (loadError ?? "不是有效的图片文件。");
                    return false;
                }

                string directory = BackgroundImageDirectory;
                if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);
                string destination = Path.Combine(directory, "theme-background" + extension);
                string sourceFull = Path.GetFullPath(sourcePath);
                string destinationFull = Path.GetFullPath(destination);
                if (!string.Equals(sourceFull, destinationFull, StringComparison.OrdinalIgnoreCase))
                {
                    string[] existing = Directory.GetFiles(directory, "theme-background.*");
                    for (int i = 0; i < existing.Length; i++)
                    {
                        try
                        {
                            if (!string.Equals(Path.GetFullPath(existing[i]), destinationFull, StringComparison.OrdinalIgnoreCase))
                            {
                                File.Delete(existing[i]);
                            }
                        }
                        catch
                        {
                        }
                    }
                    File.Copy(sourcePath, destination, true);
                }
                storedPath = destination;
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static void DeleteBackgroundImageIfOwned(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            try
            {
                string full = Path.GetFullPath(path);
                string directory = Path.GetFullPath(BackgroundImageDirectory) + Path.DirectorySeparatorChar;
                if (full.StartsWith(directory, StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                {
                    File.Delete(full);
                }
            }
            catch
            {
            }
        }

        private static double Luminance(Color color)
        {
            return (0.299 * color.R + 0.587 * color.G + 0.114 * color.B) / 255.0;
        }

        private static Color ContrastText(Color background)
        {
            return Luminance(background) > 0.58 ? Hex("#111820") : Colors.White;
        }

        private static Color Mix(Color first, Color second, double amount)
        {
            if (amount < 0) amount = 0;
            if (amount > 1) amount = 1;
            return Color.FromRgb(
                (byte)Math.Round(first.R + (second.R - first.R) * amount),
                (byte)Math.Round(first.G + (second.G - first.G) * amount),
                (byte)Math.Round(first.B + (second.B - first.B) * amount));
        }

        private static Color Lighten(Color color, double amount)
        {
            return Mix(color, Colors.White, amount);
        }

        private static Color Darken(Color color, double amount)
        {
            return Mix(color, Colors.Black, amount);
        }
    }
}
