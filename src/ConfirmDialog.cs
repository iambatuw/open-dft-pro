using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace OpenDFT
{
    public static class ConfirmDialog
    {
        public static Style CreateButtonStyle(string normalBg, string hoverBg, string pressBg, string borderHex, string fgHex, int corner = 2, string top = null)
        {
            var style = new Style(typeof(Button));
            Brush background = Brush(normalBg);
            if (top != null)
            {
                background = new LinearGradientBrush(Hex(top), Hex(normalBg), 90);
                background.Freeze();
            }
            style.Setters.Add(new Setter(Control.BackgroundProperty, background));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Brush(fgHex)));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Brush(borderHex)));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.CursorProperty, System.Windows.Input.Cursors.Hand));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));

            var borderFactory = new FrameworkElementFactory(typeof(Border), "PART_Border");
            borderFactory.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            borderFactory.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            borderFactory.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(corner));
            borderFactory.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));

            var cpFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            cpFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            cpFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            cpFactory.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            borderFactory.AppendChild(cpFactory);

            style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Button)) { VisualTree = borderFactory }));

            var hoverTrigger = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hoverTrigger.Setters.Add(new Setter(Control.BackgroundProperty, Brush(hoverBg)));
            style.Triggers.Add(hoverTrigger);

            var pressTrigger = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressTrigger.Setters.Add(new Setter(Control.BackgroundProperty, Brush(pressBg)));
            style.Triggers.Add(pressTrigger);

            var disTrigger = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disTrigger.Setters.Add(new Setter(Control.BackgroundProperty, Brush("#E5E7EB")));
            disTrigger.Setters.Add(new Setter(Control.BorderBrushProperty, Brush("#CCCCCC")));
            disTrigger.Setters.Add(new Setter(Control.ForegroundProperty, Brush("#888888")));
            style.Triggers.Add(disTrigger);

            return style;
        }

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

        public static bool Show(Window owner, CommandPreview preview)
        {
            var win = new Window
            {
                Title = preview.Blocked ? "Security Guard - OpenDFT" : "Operation Confirm - OpenDFT",
                Width = 520,
                Height = 300,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = owner,
                ResizeMode = ResizeMode.NoResize,
                Background = Brush("#FFFFFF"),
                Foreground = Brush("#222222"),
                FontFamily = new FontFamily("Segoe UI")
            };
            TextOptions.SetTextFormattingMode(win, TextFormattingMode.Display);

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var topBar = new Border { Background = Brush("#5A5E63"), Padding = new Thickness(12, 0, 12, 0) };
            var topDock = new DockPanel();
            string badgeColor = preview.Blocked ? "#D32F2F" :
                                preview.Risk == ActionRiskLevel.High ? "#E67E22" :
                                preview.Risk == ActionRiskLevel.Medium ? "#F59E0B" : "#1575B8";

            var badge = new Border
            {
                Background = Brush(badgeColor),
                CornerRadius = new CornerRadius(2),
                Padding = new Thickness(8, 2, 8, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = preview.Blocked ? "BLOCKED" : preview.Risk.ToString().ToUpperInvariant(),
                    Foreground = Brushes.White,
                    FontSize = 10.5,
                    FontWeight = FontWeights.SemiBold
                }
            };
            DockPanel.SetDock(badge, Dock.Right);
            topDock.Children.Add(badge);
            topDock.Children.Add(new TextBlock
            {
                Text = preview.Title,
                Foreground = Brushes.White,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            });
            topBar.Child = topDock;
            Grid.SetRow(topBar, 0);
            root.Children.Add(topBar);

            var body = new Grid { Margin = new Thickness(14) };
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var cmdBox = new Border
            {
                Background = Brush("#F2F2F2"),
                BorderBrush = Brush("#BFBFBF"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8),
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

            var btnPanel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            bool confirmed = false;

            var cancelBtn = new Button
            {
                Content = preview.Blocked ? "Close" : "Cancel",
                Width = 88,
                Height = 26,
                Style = CreateButtonStyle("#F2F2F2", "#E2E2E2", "#D4D4D4", "#B5B5B5", "#333333")
            };
            cancelBtn.Click += (s, e) => { confirmed = false; win.Close(); };
            btnPanel.Children.Add(cancelBtn);

            if (!preview.Blocked)
            {
                string nBg = preview.Risk == ActionRiskLevel.High ? "#D32F2F" : "#1575B8";
                string hBg = preview.Risk == ActionRiskLevel.High ? "#E53935" : "#1C87D4";
                string pBg = preview.Risk == ActionRiskLevel.High ? "#B71C1C" : "#0E5A91";
                string bBd = preview.Risk == ActionRiskLevel.High ? "#B71C1C" : "#12659E";
                var okBtn = new Button
                {
                    Content = "Confirm & Execute",
                    Width = 130,
                    Height = 26,
                    Margin = new Thickness(8, 0, 0, 0),
                    Style = CreateButtonStyle(nBg, hBg, pBg, bBd, "#FFFFFF")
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
