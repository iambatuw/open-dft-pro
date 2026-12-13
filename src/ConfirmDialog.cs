using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace OpenDFT
{
    public static class ConfirmDialog
    {
        private static Color Hex(string hex)
        {
            return (Color)ColorConverter.ConvertFromString(hex);
        }

        private static SolidColorBrush Brush(string hex)
        {
            var b = new SolidColorBrush(Hex(hex));
            b.Freeze();
            return b;
        }

        public static bool Show(Window owner, CommandPreview preview, bool isDryRun)
        {
            var win = new Window
            {
                Title = preview.Blocked ? "Güvenlik Engeli - OpenDFT" : "İşlem Onayı - OpenDFT",
                Width = 540,
                Height = 330,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                ResizeMode = ResizeMode.NoResize,
                Background = Brush("#1E2128"),
                Foreground = Brush("#E2E8F0"),
                FontFamily = new FontFamily("Segoe UI")
            };

            var root = new Grid { Margin = new Thickness(18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Header + Risk badge
            var headerPanel = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var titleTb = new TextBlock
            {
                Text = preview.Title,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("#F8FAFC"),
                VerticalAlignment = VerticalAlignment.Center
            };

            string badgeColor = preview.Blocked ? "#DC2626" :
                                preview.Risk == ActionRiskLevel.High ? "#EA580C" :
                                preview.Risk == ActionRiskLevel.Medium ? "#D97706" : "#0284C7";
            string badgeText = preview.Blocked ? "ENGELLENDİ" :
                               isDryRun ? "DRY-RUN ÖNİZLEME" :
                               preview.Risk == ActionRiskLevel.High ? "YÜKSEK RİSK" :
                               preview.Risk == ActionRiskLevel.Medium ? "ORTA RİSK" : "DÜŞÜK RİSK";

            var badge = new Border
            {
                Background = Brush(badgeColor),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(8, 3, 8, 3),
                HorizontalAlignment = HorizontalAlignment.Right,
                Child = new TextBlock
                {
                    Text = badgeText,
                    FontSize = 11,
                    FontWeight = FontWeights.Bold,
                    Foreground = Brushes.White
                }
            };
            DockPanel.SetDock(badge, Dock.Right);
            headerPanel.Children.Add(badge);
            headerPanel.Children.Add(titleTb);
            Grid.SetRow(headerPanel, 0);
            root.Children.Add(headerPanel);

            // Command Box
            var cmdBox = new Border
            {
                Background = Brush("#14161D"),
                BorderBrush = Brush("#2B3040"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 12),
                Child = new TextBox
                {
                    Text = preview.DisplayCommand,
                    IsReadOnly = true,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = Brush("#38BDF8"),
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            Grid.SetRow(cmdBox, 1);
            root.Children.Add(cmdBox);

            // Warning / Block Reason
            var msgBox = new Border
            {
                Background = Brush(preview.Blocked ? "#2B181B" : "#1B2230"),
                BorderBrush = Brush(preview.Blocked ? "#7F1D1D" : "#2D3B55"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(12),
                Margin = new Thickness(0, 0, 0, 14),
                Child = new TextBlock
                {
                    Text = preview.Blocked ? preview.BlockReason : preview.Warning,
                    Foreground = Brush(preview.Blocked ? "#FCA5A5" : "#CBD5E1"),
                    FontSize = 12.5,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            Grid.SetRow(msgBox, 2);
            root.Children.Add(msgBox);

            // Buttons
            var btnPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            bool confirmed = false;

            var cancelBtn = new Button
            {
                Content = preview.Blocked ? "Kapat" : "İptal",
                Width = 95,
                Height = 32,
                Background = Brush("#252836"),
                Foreground = Brush("#E2E8F0"),
                BorderBrush = Brush("#363B4E"),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            cancelBtn.Click += (s, e) => { confirmed = false; win.Close(); };
            btnPanel.Children.Add(cancelBtn);

            if (!preview.Blocked)
            {
                var okBtn = new Button
                {
                    Content = isDryRun ? "Simülasyonu Çalıştır" : "Onayla ve Çalıştır",
                    Width = 150,
                    Height = 32,
                    Margin = new Thickness(10, 0, 0, 0),
                    Background = Brush(preview.Risk == ActionRiskLevel.High ? "#DC2626" : "#007ACC"),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    FontWeight = FontWeights.SemiBold,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                okBtn.Click += (s, e) => { confirmed = true; win.Close(); };
                btnPanel.Children.Add(okBtn);
            }

            Grid.SetRow(btnPanel, 3);
            root.Children.Add(btnPanel);

            win.Content = root;
            win.ShowDialog();
            return confirmed;
        }
    }
}
