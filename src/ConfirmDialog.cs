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
                Title = preview.Blocked ? "Security Guard - Blocked" : "OpenDFT Operation Confirm",
                Width = 530,
                Height = 310,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                ResizeMode = ResizeMode.NoResize,
                Background = Brush("#FFFFFF"),
                Foreground = Brush("#222222"),
                FontFamily = new FontFamily("Segoe UI")
            };

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // Top bar matching DFT Pro header
            var topBar = new Border
            {
                Background = Brush("#5A5E63"),
                Padding = new Thickness(12, 0, 12, 0)
            };
            var topDock = new DockPanel();
            string badgeColor = preview.Blocked ? "#D32F2F" :
                                preview.Risk == ActionRiskLevel.High ? "#E67E22" :
                                preview.Risk == ActionRiskLevel.Medium ? "#F59E0B" : "#1575B8";
            string badgeText = preview.Blocked ? "BLOCKED" :
                               isDryRun ? "DRY-RUN" : preview.Risk.ToString().ToUpperInvariant();

            var badge = new Border
            {
                Background = Brush(badgeColor),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(8, 2, 8, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = badgeText, Foreground = Brushes.White, FontSize = 10.5, FontWeight = FontWeights.Bold }
            };
            DockPanel.SetDock(badge, Dock.Right);
            topDock.Children.Add(badge);
            topDock.Children.Add(new TextBlock
            {
                Text = preview.Title,
                Foreground = Brushes.White,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12.5,
                VerticalAlignment = VerticalAlignment.Center
            });
            topBar.Child = topDock;
            Grid.SetRow(topBar, 0);
            root.Children.Add(topBar);

            // Body
            var body = new Grid { Margin = new Thickness(16) };
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var cmdBox = new Border
            {
                Background = Brush("#F2F2F2"),
                BorderBrush = Brush("#BFBFBF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9),
                Margin = new Thickness(0, 0, 0, 10),
                Child = new TextBox
                {
                    Text = preview.DisplayCommand,
                    IsReadOnly = true,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = Brush("#111111"),
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            Grid.SetRow(cmdBox, 0);
            body.Children.Add(cmdBox);

            var warnBorder = new Border
            {
                Background = Brush(preview.Blocked ? "#FFF1F2" : "#F8FAFC"),
                BorderBrush = Brush(preview.Blocked ? "#FDA4AF" : "#CBD5E1"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 12),
                Child = new TextBlock
                {
                    Text = preview.Blocked ? preview.BlockReason : preview.Warning,
                    Foreground = Brush(preview.Blocked ? "#991B1B" : "#334155"),
                    FontSize = 12,
                    TextWrapping = TextWrapping.Wrap
                }
            };
            Grid.SetRow(warnBorder, 1);
            body.Children.Add(warnBorder);

            var btnPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            bool confirmed = false;

            var cancelBtn = new Button
            {
                Content = preview.Blocked ? "Close" : "Cancel",
                Width = 90,
                Height = 28,
                Background = Brush("#F2F2F2"),
                Foreground = Brush("#333333"),
                BorderBrush = Brush("#B5B5B5"),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.Hand
            };
            cancelBtn.Click += (s, e) => { confirmed = false; win.Close(); };
            btnPanel.Children.Add(cancelBtn);

            if (!preview.Blocked)
            {
                var okBtn = new Button
                {
                    Content = isDryRun ? "Simulate (Dry-Run)" : "Confirm & Run",
                    Width = 135,
                    Height = 28,
                    Margin = new Thickness(8, 0, 0, 0),
                    Background = Brush(preview.Risk == ActionRiskLevel.High ? "#D32F2F" : "#1575B8"),
                    Foreground = Brushes.White,
                    BorderThickness = new Thickness(0),
                    FontWeight = FontWeights.SemiBold,
                    Cursor = System.Windows.Input.Cursors.Hand
                };
                okBtn.Click += (s, e) => { confirmed = true; win.Close(); };
                btnPanel.Children.Add(okBtn);
            }

            Grid.SetRow(btnPanel, 2);
            body.Children.Add(btnPanel);

            Grid.SetRow(body, 1);
            root.Children.Add(body);

            win.Content = root;
            win.ShowDialog();
            return confirmed;
        }
    }
}
