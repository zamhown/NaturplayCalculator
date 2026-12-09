using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using NaturplayCalculator.Desktop.Controls;
using NaturplayCalculator.Presentation;
using NaturplayCalculator.Presentation.Layout;

namespace NaturplayCalculator.Desktop;

public sealed partial class MainView
{
    // The visible cap sits this far inside each hit cell (InstrumentKeyStyle).
    private const double KeyCapInset = 3;
    private const double MathInset = 4, MathVerticalInset = 6;
    // Words set the size of a key family. A structure such as a fraction is drawn a step
    // larger, so its parts stay as legible as the words beside it.
    private const double StructureScale = 1.3;
    // Constants are written a step quieter than the digits they share a card with.
    private readonly HashSet<FormulaView> quietFaces = new();
    private static readonly Dictionary<string, ScientificKey> ConstantKeys = new()
    {
        ["e"] = new("e", "e", "自然常数"), ["π"] = new("π", @"\pi", "圆周率"), ["i"] = new("i", "i", "虚数单位"),
        ["x"] = new("x", "x", "未知数 x（符号计算中的任意变量）")
    };

    private void BuildKeyboard()
    {
        keyTypeSizes.Clear(); mathKeys.Clear(); renderedFaceSizes.Clear(); placedKeys.Clear(); keyPairs.Clear(); quietFaces.Clear();
        foreach (var running in turning.Values) running.Stop();
        turning.Clear();
        equalsKey = null;
        keyLayer.Children.Clear(); navigationHost.Children.Clear();
        navigationHost.Children.Add(Navigation());
        AddGlider();
        foreach (var slot in layout.Keys)
        {
            var key = CreateKey(slot);
            AttachMotion(key);
            placedKeys.Add((slot, key)); keyLayer.Children.Add(key);
        }
        PlaceKeys(); UpdateKeyTypography(); UpdateEditorToolSizes();
    }

    private Button CreateKey(KeySlot slot) => slot.Group switch
    {
        KeyGroup.Function => MathKey(ScientificKeypad.Functions[slot.Index], 17, slot.Group),
        KeyGroup.Template => MathKey(ScientificKeypad.Templates[slot.Index], 18.5, slot.Group),
        KeyGroup.Constant => MathKey(new ScientificKeyPair(ConstantKeys[slot.Label], ConstantKeys[slot.Label]), 26, slot.Group),
        KeyGroup.Digit => KeyButton(slot.Label, 32, slot.Group),
        KeyGroup.Arithmetic or KeyGroup.Equals => KeyButton(slot.Label, 28, slot.Group),
        KeyGroup.Structure when slot.Label == "group" => MathKey(new ScientificKeyPair(ScientificKeypad.Group, ScientificKeypad.Group), 17, slot.Group),
        KeyGroup.Structure => KeyButton(slot.Label, slot.Label == "," ? 32 : 24, slot.Group),
        _ => KeyButton(slot.Label, 17, slot.Group)
    };

    private void PlaceKeys()
    {
        PlaceCards();
        for (int i = 0; i < placedKeys.Count && i < layout.Keys.Count; i++)
        {
            var slot = layout.Keys[i]; var key = placedKeys[i].Key;
            var cell = IsControl(slot.Group) ? ControlCell(slot.Bounds) : slot.Bounds;
            Place(key, cell);
            key.CornerRadius = new CornerRadius(KeyRadius(slot.Group, cell));
            placedKeys[i] = (slot, key);
        }
    }

    private static bool IsControl(KeyGroup group) => group is KeyGroup.Modifier or KeyGroup.Clear;

    // The height of a control capsule in a row: about two thirds of the row, and never
    // below a comfortable native size.
    private double ControlHeight(double row) => Math.Max(1, Math.Min(row - 2 * KeyCapInset, Math.Max(row * .64, 30 / layout.Scale)));

    // 2nd, ƒ, DEL and AC are capsules centred in their cells, level with the navigation pad.
    private LayoutRect ControlCell(LayoutRect cell)
    {
        double height = ControlHeight(cell.Height) + 2 * KeyCapInset;
        return new LayoutRect(cell.X, cell.Y + (cell.Height - height) / 2, cell.Width, height);
    }

    // A control is a full capsule. Every other cap, shown under the pointer, and the
    // equals key share the centre of their card's corner.
    private static double KeyRadius(KeyGroup group, LayoutRect cell)
    {
        double side = Math.Max(0, Math.Min(cell.Width, cell.Height) - 2 * KeyCapInset);
        return IsControl(group) ? side / 2 : Math.Min(CardRadius - KeyCapInset, side / 2);
    }

    // The cards carry the hierarchy, so a key rests as a glyph and takes a rounded cap
    // only under the pointer. The controls are capsules: DEL and AC in orange, an armed
    // 2nd in the accent. Equals is the only saturated key.
    private Brush KeyFill(KeyGroup group, string label) => group switch
    {
        KeyGroup.Equals => SystemBrush("systemRedColor"),
        KeyGroup.Clear => Wash("systemOrangeColor", dark ? .2 : .16),
        KeyGroup.Modifier => label == "2nd" && shifted ? Wash("controlAccentColor", .24) : ControlFill(),
        _ => TransparentBrush()
    };

    // The quiet fill of a neutral control capsule.
    private SolidColorBrush ControlFill() => Wash("labelColor", dark ? .09 : .07);

    private SolidColorBrush Wash(string name, double opacity)
    {
        var color = SystemColor(name);
        return new(Windows.UI.Color.FromArgb((byte)Math.Round(color.A * opacity), color.R, color.G, color.B));
    }

    // In a light window the orange glyphs of DEL and AC are deepened so they stay
    // legible on a faint cap (about 3.5:1) without a saturated fill.
    private SolidColorBrush ClearInk()
    {
        var orange = SystemColor("systemOrangeColor");
        return dark ? new(orange) : new(Windows.UI.Color.FromArgb(255, (byte)(orange.R * .65), (byte)(orange.G * .65), (byte)(orange.B * .65)));
    }

    private void ConfigureKey(Button key, KeyGroup group, string label)
    {
        key.Style = NativeWindow.Style("InstrumentKeyStyle");
        key.Padding = new Thickness(0); key.Margin = new Thickness(0);
        key.Background = KeyFill(group, label);
    }

    private Button MathKey(ScientificKeyPair pair, double size, KeyGroup group)
    {
        var spec = pair.At(shifted);
        // The second layer turns faces over in place, so read the face at click time.
        Button key = null!;
        key = Button("", () => Key(mathKeys[key].Key.Operation), spec.Help);
        keyPairs[key] = pair;
        ConfigureKey(key, group, spec.Operation); key.Tag = spec.Operation;
        if (!shifted && pair.First != pair.Second) ToolTipService.SetToolTip(key, spec.Help + "\n2nd：" + pair.Second.Help);
        var face = new FormulaView { IsHitTestVisible = false, FitToInk = true, LabelFace = true };
        if (group == KeyGroup.Constant) quietFaces.Add(face);
        key.Content = KeyFaceBox(key, face, size, MathInset, MathVerticalInset);
        mathKeys[key] = (spec, face, size);
        return key;
    }

    private static TextBlock KeyLabel(Button key) => (TextBlock)((Viewbox)key.Content).Child;

    private static Viewbox KeyFaceBox(Button key, UIElement face, double size, double inset, double verticalInset = 10)
    {
        var box = new Viewbox
        {
            Child = face, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Width = 40, Height = size * 1.35, IsHitTestVisible = false
        };
        key.SizeChanged += (_, _) => (box.Width, box.Height) = FaceArea(key.ActualWidth, key.ActualHeight, inset, verticalInset);
        return box;
    }

    private static (double Width, double Height) FaceArea(double keyWidth, double keyHeight, double inset, double verticalInset)
    {
        // A long face kept at native size in a small window still leaves its
        // cap a proportional side margin instead of running into the edges.
        double width = keyWidth - 2 * KeyCapInset;
        return (Math.Max(1, width - Math.Max(inset, width * .18)), Math.Max(1, keyHeight - 2 * KeyCapInset - verticalInset));
    }

    private Button KeyButton(string label, double size, KeyGroup group)
    {
        string help = label switch
        {
            "DEL" => "删除前一个字符或模板", "AC" => "清空当前算式", "=" => "计算  Return",
            "2nd" => shifted ? "返回第一功能" : "第二功能，仅作用于下一键", "ƒ" => "全部函数与常数",
            "(" => "打开括号", ")" => "退出括号", "," => "分隔参数；双逗号换行", _ => label
        };
        var key = Button(label, () => Key(label == "DEL" ? "⌫" : label), help);
        ConfigureKey(key, group, label); key.Tag = label;
        // The separator keeps its baseline face wherever a posture places it.
        bool digit = group == KeyGroup.Digit || label == ",";
        string face = label == "2nd" && shifted ? "1st" : label;
        double fontSize = label == "ƒ" ? 22 : size;
        TextBlock text = digit ? Text(face, fontSize) : CenteredSymbol.Create();
        if (!digit)
        {
            text.Text = face; text.FontSize = fontSize; text.FontFamily = new FontFamily(NativeWindow.InterfaceFont);
            text.Foreground = SystemBrush("labelColor");
        }
        if (digit) text.FontWeight = FontWeights.Light;
        else if (group is KeyGroup.Arithmetic or KeyGroup.Clear) text.FontWeight = FontWeights.Medium;
        key.Content = KeyFaceBox(key, text, fontSize, label == "2nd" ? 6 : 10, digit ? 4 : 6);
        text.TextAlignment = TextAlignment.Center; keyTypeSizes[key] = fontSize;
        Brush? ink = group switch
        {
            KeyGroup.Clear => ClearInk(),
            KeyGroup.Equals => SystemBrush("whiteColor"),
            _ when label == "2nd" && shifted => SystemBrush("controlAccentColor"),
            _ => null
        };
        if (ink != null) key.Foreground = text.Foreground = ink;
        if (label == "=")
        {
            equalsKey = key;
            text.LayoutUpdated += (_, _) => UpdateMenuSymbolSize();
        }
        if (label == "ƒ") key.Flyout = FunctionMenu();
        return key;
    }

    private void UpdateKeyTypography()
    {
        // Keep a readable physical type size in short windows, then grow it
        // gently with the window. Each face still shrinks to fit its own cap.
        double typeScale = layout.TypeScale;
        foreach (var (key, size) in keyTypeSizes) KeyLabel(key).FontSize = size * typeScale;
        foreach (var (key, size) in FaceSizes()) ShowFace(key, size);
    }

    // One size per key family (the function table, the templates, π e i): the
    // largest at which every word of either layer fits, so turning to the second
    // layer never resizes a face. Words use it exactly and share a baseline on
    // every row; structures such as fractions use it too but may still shrink.
    private Dictionary<Button, double> FaceSizes()
    {
        double typeScale = layout.TypeScale;
        var sizes = new Dictionary<Button, double>();
        foreach (var family in placedKeys.Where(placed => mathKeys.ContainsKey(placed.Key)).GroupBy(placed => placed.Slot.Group))
        {
            double shared = double.PositiveInfinity;
            foreach (var (slot, key) in family)
            {
                double size = mathKeys[key].Size * typeScale;
                var (width, height) = FaceArea(slot.Bounds.Width, slot.Bounds.Height, MathInset, MathVerticalInset);
                foreach (var spec in new[] { keyPairs[key].First, keyPairs[key].Second })
                {
                    var ink = FormulaView.MeasureInk(spec.Latex, size, true);
                    if (ink.IsWord) shared = Math.Min(shared, size * Math.Min(1, Math.Min((width - 3) / ink.Width, (height - 3) / ink.Height) * .97));
                }
            }
            foreach (var (_, key) in family) sizes[key] = Math.Max(1, Math.Min(mathKeys[key].Size * typeScale, shared));
        }
        return sizes;
    }

    private void ShowFace(Button key, double size)
    {
        var (spec, face, _) = mathKeys[key];
        bool word = FormulaView.MeasureInk(spec.Latex, 1, true).IsWord;
        // Rescaling a word in its box would move its baseline off the row's.
        ((Viewbox)key.Content).Stretch = word ? Stretch.None : Stretch.Uniform;
        // A named function keeps the size of its name on either layer, with or without an exponent.
        bool named = spec.Latex.Contains("operatorname", StringComparison.Ordinal);
        RenderFace(face, spec, word || named ? size : size * StructureScale);
    }

    // Laying out a face is the expensive step; skip it unless the formula or a
    // visible size changes. A face turned to the second layer keeps its size.
    private void RenderFace(FormulaView face, ScientificKey spec, double size)
    {
        if (face.Latex == spec.Latex && renderedFaceSizes.TryGetValue(face, out double rendered) && Math.Abs(rendered - size) <= size * .005) return;
        renderedFaceSizes[face] = size;
        face.SetFormula(spec.Latex, size, SystemColor(quietFaces.Contains(face) ? "secondaryLabelColor" : "labelColor"),
            SystemColor("controlAccentColor"), SlotColor());
    }
}
