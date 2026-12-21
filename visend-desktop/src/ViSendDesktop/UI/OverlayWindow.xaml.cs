using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ViSendDesktop.Models;
using ViSendDesktop.Native;

namespace ViSendDesktop.UI;

public partial class OverlayWindow : Window
{
    public bool ExcludeFromCaptureSupported { get; private set; }

    public OverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) =>
        {
            ExcludeFromCaptureSupported = Win32Interop.ApplyClickThroughOverlayStyle(this);
        };
    }

    public void RenderOverlay(Win32Interop.RECT cropScreenRect, List<OverlayBubbleItem> items, double dpiScale)
    {
        if (items == null || items.Count == 0 || cropScreenRect.Width <= 0 || cropScreenRect.Height <= 0)
        {
            ClearAndHide();
            return;
        }

        double scale = dpiScale > 0.5 ? dpiScale : 1.0;
        Left = cropScreenRect.Left / scale;
        Top = cropScreenRect.Top / scale;
        Width = cropScreenRect.Width / scale;
        Height = cropScreenRect.Height / scale;

        OverlayCanvas.Children.Clear();

        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.TranslatedVi)) continue;

            double bx = item.PxX / scale;
            double by = item.PxY / scale;
            double bw = Math.Max(42.0, item.PxWidth / scale);
            double bh = Math.Max(20.0, item.PxHeight / scale);

            var bgColor = Color.FromArgb(246, item.FillR, item.FillG, item.FillB);
            var borderColor = item.UseLightText
                ? Color.FromArgb(200, 0x2E, 0x43, 0x58)
                : Color.FromArgb(200, 0xCB, 0xD5, 0xE1);
            var fgColor = item.UseLightText
                ? Color.FromRgb(0xF1, 0xF5, 0xF9)
                : Color.FromRgb(0x0F, 0x17, 0x2A);

            double padH = item.IsButton ? 6.0 : 8.0;
            double padV = item.IsButton ? 3.0 : 4.5;
            double fontSize = ComputeAdaptiveFontSize(bw - padH * 2, bh - padV * 2, item.TranslatedVi.Length, item.IsButton);

            var textBlock = new TextBlock
            {
                Text = item.TranslatedVi,
                Foreground = new SolidColorBrush(fgColor),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = fontSize,
                FontWeight = item.IsButton ? FontWeights.SemiBold : FontWeights.Normal,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = item.IsButton ? TextAlignment.Center : TextAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                LineHeight = fontSize * 1.24,
                TextTrimming = TextTrimming.CharacterEllipsis
            };

            UIElement content;
            if (!item.IsButton && bw >= 120 && bh >= 32)
            {
                var grid = new Grid();
                grid.Children.Add(textBlock);

                var tag = new TextBlock
                {
                    Text = "VI",
                    FontSize = 8.5,
                    FontWeight = FontWeights.Bold,
                    Foreground = new SolidColorBrush(item.UseLightText
                        ? Color.FromArgb(120, 0x7D, 0xD3, 0xFC)
                        : Color.FromArgb(130, 0x02, 0x84, 0xC7)),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, -2, -2)
                };
                grid.Children.Add(tag);
                content = grid;
            }
            else
            {
                content = textBlock;
            }

            var border = new Border
            {
                Width = bw,
                MinHeight = bh,
                MaxHeight = Math.Max(bh, bh + 18),
                Background = new SolidColorBrush(bgColor),
                BorderBrush = new SolidColorBrush(borderColor),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(item.IsButton ? 7 : 10),
                Padding = new Thickness(padH, padV, padH, padV),
                Child = content,
                IsHitTestVisible = false
            };

            Canvas.SetLeft(border, bx);
            Canvas.SetTop(border, by);
            OverlayCanvas.Children.Add(border);
        }

        if (!IsVisible)
        {
            Show();
        }
    }

    public void UpdateWindowPosition(Win32Interop.RECT cropScreenRect, double dpiScale)
    {
        if (!IsVisible) return;
        double scale = dpiScale > 0.5 ? dpiScale : 1.0;
        Left = cropScreenRect.Left / scale;
        Top = cropScreenRect.Top / scale;
    }

    public void ClearAndHide()
    {
        OverlayCanvas.Children.Clear();
        if (IsVisible)
        {
            Hide();
        }
    }

    private static double ComputeAdaptiveFontSize(double availW, double availH, int charCount, bool isButton)
    {
        if (charCount <= 0 || availW <= 10 || availH <= 10) return 12.0;
        if (isButton) return Math.Clamp(availH * 0.48, 10.5, 12.5);

        double areaPerChar = (availW * availH) / charCount;
        // Heuristic: ~68 px^2 per char comfortable for 12px Segoe UI
        double scaled = Math.Sqrt(areaPerChar / 0.52);
        return Math.Clamp(scaled, 10.0, 12.8);
    }
}
