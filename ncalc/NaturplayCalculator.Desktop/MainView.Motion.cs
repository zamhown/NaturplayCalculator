using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using NaturplayCalculator.Presentation;
using NaturplayCalculator.Presentation.Layout;
using Windows.Foundation;
using Windows.System;

namespace NaturplayCalculator.Desktop;

// Motion answers an action and never decorates: one cap glides to the glyph key
// under the pointer, a press blooms from where it landed, typing presses the key
// it matches, the second layer turns over in place and equals lands like a seal.
// Every effect is skipped while the system asks to reduce motion.
public sealed partial class MainView
{
    private Border? glider;
    private readonly Dictionary<Button, ScientificKeyPair> keyPairs = new();
    private readonly Dictionary<Button, Storyboard> turning = new();

    private static bool Calm => MotionPreferences.ReduceMotion;
    private static bool IsGhost(Button key) => key.Background is SolidColorBrush { Color.A: 0 };

    private void AddGlider()
    {
        glider = new Border
        {
            Background = SystemBrush("secondarySystemFillColor"), Opacity = 0,
            IsHitTestVisible = false, RenderTransform = new TranslateTransform()
        };
        keyLayer.Children.Add(glider);
    }

    private void AttachMotion(Button key)
    {
        key.AddHandler(PointerEnteredEvent, new PointerEventHandler((_, _) => GlideTo(key)), true);
        key.AddHandler(PointerPressedEvent, new PointerEventHandler((_, e) => Bloom(key, e.GetCurrentPoint(key).Position)), true);
        key.Loaded += (_, _) => UpdateHoverLayer(key);
    }

    // A glyph key has no cap of its own; the shared glider is its hover cap.
    private static void UpdateHoverLayer(Button key)
    {
        if (TemplatePart(key, "Feedback") is { } hover) hover.Visibility = IsGhost(key) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void GlideTo(Button key)
    {
        if (glider == null) return;
        if (!IsGhost(key)) { HideGlider(); return; }
        // Only a visible cap travels; a hidden one appears in place.
        double time = Calm || glider.Opacity < .05 ? 0 : 160;
        glider.CornerRadius = key.CornerRadius;
        double width = Math.Max(0, key.Width - 2 * KeyCapInset), height = Math.Max(0, key.Height - 2 * KeyCapInset);
        // An element that was never sized has no width or height to animate from.
        if (double.IsNaN(glider.Width) || double.IsNaN(glider.Height)) { glider.Width = width; glider.Height = height; }
        var board = new Storyboard();
        Animate(board, glider.RenderTransform, "X", Canvas.GetLeft(key) + KeyCapInset, time);
        Animate(board, glider.RenderTransform, "Y", Canvas.GetTop(key) + KeyCapInset, time);
        Animate(board, glider, "Width", width, time, dependent: true);
        Animate(board, glider, "Height", height, time, dependent: true);
        Animate(board, glider, "Opacity", 1, Calm ? 0 : 90);
        board.Begin();
    }

    private void HideGlider()
    {
        if (glider == null) return;
        var board = new Storyboard();
        Animate(board, glider, "Opacity", 0, Calm ? 0 : 140);
        board.Begin();
    }

    // The pressed tint grows out of the point that was pressed.
    private static void Bloom(Button key, Point at)
    {
        if (Calm || TemplatePart(key, "PressedFeedback") is not Border bloom) return;
        double width = Math.Max(1, key.ActualWidth - 2 * KeyCapInset), height = Math.Max(1, key.ActualHeight - 2 * KeyCapInset);
        bloom.RenderTransformOrigin = new Point(Math.Clamp((at.X - KeyCapInset) / width, 0, 1), Math.Clamp((at.Y - KeyCapInset) / height, 0, 1));
        if (bloom.RenderTransform is not ScaleTransform scale) bloom.RenderTransform = scale = new ScaleTransform();
        var board = new Storyboard();
        Animate(board, scale, "ScaleX", 1, 240, new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 }, from: .3);
        Animate(board, scale, "ScaleY", 1, 240, new ExponentialEase { EasingMode = EasingMode.EaseOut, Exponent = 5 }, from: .3);
        board.Begin();
    }

    // A key typed on the hardware keyboard briefly presses its twin on screen,
    // so the instrument answers the keyboard and quietly teaches its layout.
    private void EchoKey(NativeKeyboard.Key typed)
    {
        if (typed.Command || typed.Option) return;
        string? label = typed.Code switch
        {
            VirtualKey.Enter => "=",
            VirtualKey.Back or VirtualKey.Delete => "DEL",
            VirtualKey.Escape => "AC",
            _ => typed.Text switch
            {
                "-" => "−", "*" => "×", "/" => "÷", "^" => "xʸ", "!" => "n!",
                { Length: 1 } text when "0123456789.,+()%x".Contains(text, StringComparison.Ordinal) => text,
                _ => null
            }
        };
        foreach (var (_, key) in placedKeys)
            if (label != null && Equals(key.Tag, label)) { Echo(key); return; }
    }

    private async void Echo(Button key)
    {
        VisualStateManager.GoToState(key, "Pressed", true);
        await Task.Delay(110);
        if (key.IsLoaded) VisualStateManager.GoToState(key, key.IsPointerOver ? "PointerOver" : "Normal", true);
    }

    // Equals sinks and springs back past its rest, like a seal pressed onto the page.
    private static void Stamp(Button? key)
    {
        if (key == null || Calm) return;
        var scale = KeyTransform(key);
        scale.CenterX = key.Width / 2; scale.CenterY = key.Height / 2;
        var board = new Storyboard();
        foreach (string axis in new[] { "ScaleX", "ScaleY" })
        {
            var frames = new DoubleAnimationUsingKeyFrames();
            frames.KeyFrames.Add(new EasingDoubleKeyFrame
            {
                KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(70)), Value = .88,
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
            frames.KeyFrames.Add(new EasingDoubleKeyFrame
            {
                KeyTime = KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400)), Value = 1,
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .8 }
            });
            Storyboard.SetTarget(frames, scale); Storyboard.SetTargetProperty(frames, axis);
            board.Children.Add(frames);
        }
        board.Begin();
    }

    // The second layer turns over in place, column by column: each face lifts
    // away and its alternate rises into the same cap. Keys keep their identity.
    private void ApplyShift()
    {
        var turned = new List<(KeySlot Slot, Button Key)>();
        foreach (var (slot, key) in placedKeys)
        {
            if (slot.Label == "2nd") { RefreshShiftKey(key); continue; }
            if (!keyPairs.TryGetValue(key, out var pair) || pair.First == pair.Second) continue;
            var spec = pair.At(shifted);
            var (_, face, size) = mathKeys[key];
            mathKeys[key] = (spec, face, size);
            key.Tag = spec.Operation;
            AutomationProperties.SetName(key, spec.Help);
            ToolTipService.SetToolTip(key, shifted ? spec.Help : spec.Help + "\n2nd：" + pair.Second.Help);
            turned.Add((slot, key));
        }
        if (Calm || turned.Count == 0) { UpdateKeyTypography(); return; }
        double left = turned.Min(entry => entry.Slot.Bounds.X), top = turned.Min(entry => entry.Slot.Bounds.Y);
        double column = turned.Min(entry => entry.Slot.Bounds.Width), row = turned.Min(entry => entry.Slot.Bounds.Height);
        foreach (var (slot, key) in turned)
            Turn(key, 22 * Math.Round((slot.Bounds.X - left) / column) + 9 * Math.Round((slot.Bounds.Y - top) / row));
    }

    private void Turn(Button key, double delay)
    {
        if (turning.Remove(key, out var running)) running.Stop();
        var face = (UIElement)key.Content;
        if (face.RenderTransform is not TranslateTransform offset) face.RenderTransform = offset = new TranslateTransform();
        double lift = Math.Max(6, key.ActualHeight * .32);
        var away = new Storyboard();
        Animate(away, offset, "Y", -lift, 90, new CubicEase { EasingMode = EasingMode.EaseIn }, delay: delay);
        Animate(away, face, "Opacity", 0, 90, new CubicEase { EasingMode = EasingMode.EaseIn }, delay: delay);
        away.Completed += (_, _) =>
        {
            if (!turning.TryGetValue(key, out var current) || current != away || !mathKeys.ContainsKey(key)) return;
            if (FaceSizes().TryGetValue(key, out double size)) ShowFace(key, size);
            var back = new Storyboard();
            Animate(back, offset, "Y", 0, 260, new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .5 }, from: lift);
            Animate(back, face, "Opacity", 1, 170, from: 0);
            turning[key] = back;
            back.Begin();
        };
        turning[key] = away;
        away.Begin();
    }

    private void RefreshShiftKey(Button key)
    {
        key.Background = KeyFill(KeyGroup.Modifier, "2nd");
        var label = KeyLabel(key);
        label.Text = shifted ? "1st" : "2nd";
        key.Foreground = label.Foreground = SystemBrush(shifted ? "controlAccentColor" : "labelColor");
        string help = shifted ? "返回第一功能" : "第二功能，仅作用于下一键";
        AutomationProperties.SetName(key, help); ToolTipService.SetToolTip(key, help);
        UpdateHoverLayer(key);
        if (!IsGhost(key)) HideGlider();
    }

    // Where each key stood, in window points, before the surface is rebuilt.
    private Dictionary<(KeyGroup, string, int), Rect> KeyPlaces()
    {
        var places = new Dictionary<(KeyGroup, string, int), Rect>();
        foreach (var (slot, _) in placedKeys)
            places.TryAdd((slot.Group, slot.Label, slot.Index), new Rect(slot.Bounds.X * layout.Scale, slot.Bounds.Y * layout.Scale,
                slot.Bounds.Width * layout.Scale, slot.Bounds.Height * layout.Scale));
        return places;
    }

    // After a posture change each key glides from where it stood to its new
    // place, and a key new to this posture rises in; the page fades through.
    private void ArriveFrom(Dictionary<(KeyGroup, string, int), Rect> departed)
    {
        if (Calm || departed.Count == 0) return;
        double scale = layout.Scale;
        var arrive = new Storyboard();
        foreach (var (slot, key) in placedKeys)
        {
            var transform = KeyTransform(key);
            var easing = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .25 };
            if (departed.TryGetValue((slot.Group, slot.Label, slot.Index), out var from))
            {
                double x = from.X / scale - slot.Bounds.X, y = from.Y / scale - slot.Bounds.Y;
                double width = from.Width / scale / slot.Bounds.Width, height = from.Height / scale / slot.Bounds.Height;
                if (Math.Abs(x) < .5 && Math.Abs(y) < .5 && Math.Abs(width - 1) < .01 && Math.Abs(height - 1) < .01) continue;
                transform.CenterX = transform.CenterY = 0;
                Animate(arrive, transform, "TranslateX", 0, 360, easing, from: x);
                Animate(arrive, transform, "TranslateY", 0, 360, easing, from: y);
                Animate(arrive, transform, "ScaleX", 1, 360, easing, from: width);
                Animate(arrive, transform, "ScaleY", 1, 360, easing, from: height);
            }
            else
            {
                transform.CenterX = slot.Bounds.Width / 2; transform.CenterY = slot.Bounds.Height / 2;
                Animate(arrive, key, "Opacity", 1, 260, from: 0);
                Animate(arrive, transform, "ScaleX", 1, 320, easing, from: .8);
                Animate(arrive, transform, "ScaleY", 1, 320, easing, from: .8);
            }
        }
        Animate(arrive, page, "Opacity", 1, 220, from: .2);
        Animate(arrive, navigationHost, "Opacity", 1, 260, from: 0);
        Animate(arrive, cardLayer, "Opacity", 1, 260, from: 0);
        arrive.Begin();
    }

    private static CompositeTransform KeyTransform(Button key)
    {
        if (key.RenderTransform is not CompositeTransform transform) key.RenderTransform = transform = new CompositeTransform();
        return transform;
    }

    private static void Animate(Storyboard board, DependencyObject target, string property, double to, double milliseconds,
        EasingFunctionBase? easing = null, bool dependent = false, double? from = null, double delay = 0)
    {
        var animation = new DoubleAnimation
        {
            To = to, From = from, EnableDependentAnimation = dependent,
            Duration = new Duration(TimeSpan.FromMilliseconds(milliseconds)), BeginTime = TimeSpan.FromMilliseconds(delay),
            EasingFunction = easing ?? new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(animation, target); Storyboard.SetTargetProperty(animation, property);
        board.Children.Add(animation);
    }

    private static FrameworkElement? TemplatePart(DependencyObject root, string name)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is FrameworkElement element && element.Name == name) return element;
            if (TemplatePart(child, name) is { } nested) return nested;
        }
        return null;
    }
}
