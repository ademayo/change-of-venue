using Godot;

public enum UiStatusTone
{
    Info,
    Success,
    Warning,
    Error,
    Muted,
}

/// <summary>
/// House Lights design system: shared tokens and the controls the game uses.
/// Gig-poster roadhouse motif: bottle-green ink, cream lettering, tomato and chalk-blue
/// stage gels, hairline rules and slab poster titles. No glass everywhere, no neon.
/// Sizes are logical pixels; the project's canvas_items stretch scales the whole UI.
/// </summary>
public static class UiTheme
{
    // ---- color tokens (docs/UI_DESIGN.md) ---------------------------------
    public static readonly Color Ink = new("#0F211C");
    public static readonly Color Panel = new("#17332B");
    public static readonly Color Raised = new("#21453A");
    public static readonly Color Hairline = new("#355F50");
    public static readonly Color Text = new("#F2E9D8");
    public static readonly Color TextMuted = new("#9FB5A9");
    public static readonly Color Accent = new("#F47049");
    public static readonly Color AccentAlt = new("#8FC7E8");
    public static readonly Color Success = new("#7FCF9A");
    public static readonly Color Warning = new("#E8B45C");
    public static readonly Color Danger = new("#F26D6D");
    public static readonly Color OnAccent = new("#0B1A16");
    public static readonly Color ScrollGrabber = new("#2E5A4B");

    // ---- typography -------------------------------------------------------
    public static readonly FontFile Sans = GD.Load<FontFile>("res://assets/fonts/FiraSans-Regular.ttf");
    public static readonly FontFile SansMedium = GD.Load<FontFile>("res://assets/fonts/FiraSans-Medium.ttf");
    public static readonly FontFile SansSemiBold = GD.Load<FontFile>("res://assets/fonts/FiraSans-SemiBold.ttf");
    public static readonly FontFile Display = GD.Load<FontFile>("res://assets/fonts/AlfaSlabOne-Regular.ttf");

    public static class TypeScale
    {
        public const int Caption = 11;
        public const int Label = 12;
        public const int Body = 13;
        public const int Button = 13;
        public const int Lead = 16;
        public const int Title = 24;
        public const int Display = 34;
    }

    public static class Spacing
    {
        public const int Xs = 4;
        public const int Sm = 6;
        public const int Md = 8;
        public const int Lg = 12;
        public const int Xl = 18;
    }

    public static class Radii
    {
        public const int Small = 2;
        public const int Panel = 3;
        public const int Card = 4;
        public const int Pill = 16;
    }

    public static class Borders
    {
        public const int Thin = 1;
        public const int Focus = 2;
    }

    public static class Elevation
    {
        public const int Flat = 0;
        public const int Floating = 1;
        public static readonly Color Shadow = new(0f, 0f, 0f, 0.32f);
    }

    public static class Motion
    {
        public const float Fast = 0.12f;
        public const float Normal = 0.22f;
        public const float Slow = 0.35f;
    }

    // ---- shared theme -----------------------------------------------------

    /// <summary>Default font plus the plain Godot controls Settings relies on.</summary>
    public static Theme CreateTheme()
    {
        var theme = new Theme { DefaultFont = Sans, DefaultFontSize = TypeScale.Body };
        theme.SetFont("font", "OptionButton", SansMedium);
        theme.SetFontSize("font_size", "OptionButton", TypeScale.Label);
        theme.SetColor("font_color", "OptionButton", Text);
        theme.SetColor("font_hover_color", "OptionButton", Text);
        theme.SetColor("font_pressed_color", "OptionButton", OnAccent);
        theme.SetColor("font_focus_color", "OptionButton", Text);
        theme.SetColor("font_disabled_color", "OptionButton", TextMuted);
        theme.SetStylebox("normal", "OptionButton", Box(Fill(0.03f), Hairline, Borders.Thin, Radii.Small, 10, 4));
        theme.SetStylebox("hover", "OptionButton", Box(Raised, Accent, Borders.Thin, Radii.Small, 10, 4));
        theme.SetStylebox("pressed", "OptionButton", Box(Accent, Accent, Borders.Thin, Radii.Small, 10, 4));
        theme.SetStylebox("focus", "OptionButton", FocusBox());
        theme.SetStylebox("disabled", "OptionButton", Box(Fill(0.02f), Fill(0.08f), Borders.Thin, Radii.Small, 10, 4));
        theme.SetStylebox("focus", "CheckButton", FocusBox());
        theme.SetFont("font", "PopupMenu", Sans);
        theme.SetFontSize("font_size", "PopupMenu", TypeScale.Label);
        theme.SetColor("font_color", "PopupMenu", Text);
        theme.SetColor("font_hover_color", "PopupMenu", Text);
        theme.SetStylebox("panel", "PopupMenu", Box(Panel, Hairline, Borders.Thin, Radii.Panel, Spacing.Sm, Spacing.Sm));
        theme.SetStylebox("hover", "PopupMenu", Box(Raised, Hairline, Borders.Thin, Radii.Small, Spacing.Xs, 3));
        return theme;
    }

    // ---- labels -----------------------------------------------------------

    public static Label Kicker(string text, Color? color = null, int size = TypeScale.Label)
    {
        var label = new Label { Text = text };
        label.AddThemeFontOverride("font", SansSemiBold);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color ?? Accent);
        return label;
    }

    public static Label DisplayLabel(string text, int size = TypeScale.Display, Color? color = null)
    {
        var label = new Label { Text = text };
        label.AddThemeFontOverride("font", Display);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color ?? Text);
        return label;
    }

    public static Label BodyLabel(string text, int size = TypeScale.Body, Color? color = null, bool wrap = false)
    {
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        if (wrap) label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.AddThemeFontOverride("font", Sans);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color ?? Text);
        return label;
    }

    public static Label RowLabel(string text)
    {
        var label = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeFontOverride("font", SansSemiBold);
        label.AddThemeFontSizeOverride("font_size", TypeScale.Label);
        label.AddThemeColorOverride("font_color", TextMuted);
        return label;
    }

    // ---- inline feedback (loading / empty / error states) -----------------

    public static Color ToneColor(UiStatusTone tone) => tone switch
    {
        UiStatusTone.Success => Success,
        UiStatusTone.Warning => Warning,
        UiStatusTone.Error => Danger,
        UiStatusTone.Muted => TextMuted,
        _ => AccentAlt,
    };

    public static Label StatusLabel(string text = "", UiStatusTone tone = UiStatusTone.Info, int size = TypeScale.Caption)
    {
        Label label = BodyLabel(text, size, ToneColor(tone));
        return label;
    }

    public static void SetStatus(Label label, string text, UiStatusTone tone = UiStatusTone.Info)
    {
        label.Text = text;
        label.AddThemeColorOverride("font_color", ToneColor(tone));
    }

    // ---- layout primitives ------------------------------------------------

    public static ColorRect Divider(VBoxContainer parent, float alpha = 1f)
    {
        var line = new ColorRect
        {
            Color = new Color(Hairline.R, Hairline.G, Hairline.B, alpha),
            CustomMinimumSize = new Vector2(0, Borders.Thin),
        };
        parent.AddChild(line);
        return line;
    }

    public static ColorRect Backdrop()
    {
        var backdrop = new ColorRect { Color = Ink, MouseFilter = Control.MouseFilterEnum.Stop };
        backdrop.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return backdrop;
    }

    /// <summary>Left rail surface with its 1px hairline edge.</summary>
    public static Control Sidebar(float width, bool blockMouse = false, float alpha = 0.97f)
    {
        var host = new Control { MouseFilter = Control.MouseFilterEnum.Ignore };
        host.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var surface = new ColorRect
        {
            Color = new Color(Panel.R, Panel.G, Panel.B, alpha),
            MouseFilter = blockMouse ? Control.MouseFilterEnum.Stop : Control.MouseFilterEnum.Ignore,
        };
        surface.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
        surface.OffsetRight = width;
        host.AddChild(surface);
        var edge = new ColorRect { Color = Hairline, MouseFilter = Control.MouseFilterEnum.Ignore };
        edge.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
        edge.OffsetLeft = width;
        edge.OffsetRight = width + Borders.Thin;
        host.AddChild(edge);
        return host;
    }

    public static HBoxContainer ListRow(int separation = Spacing.Md)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", separation);
        return row;
    }

    // ---- buttons ----------------------------------------------------------

    public static void StylePillButton(Button b, int fontSize = TypeScale.Button, int paddingX = 12, int paddingY = 0)
    {
        StyleBoxFlat normal = Box(Fill(0.03f), Hairline, Borders.Thin, Radii.Small, paddingX, paddingY);
        StyleBoxFlat hover = Box(Raised, Accent, Borders.Thin, Radii.Small, paddingX, paddingY);
        StyleBoxFlat pressed = Box(Accent, Accent, Borders.Thin, Radii.Small, paddingX, paddingY);
        StyleBoxFlat disabled = Box(Fill(0.02f), Fill(0.08f), Borders.Thin, Radii.Small, paddingX, paddingY);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", pressed);
        b.AddThemeStyleboxOverride("hover_pressed", pressed);
        b.AddThemeStyleboxOverride("focus", FocusBox());
        b.AddThemeStyleboxOverride("disabled", disabled);
        b.AddThemeFontOverride("font", SansMedium);
        b.AddThemeFontSizeOverride("font_size", fontSize);
        b.AddThemeColorOverride("font_color", Text);
        b.AddThemeColorOverride("font_hover_color", Text);
        b.AddThemeColorOverride("font_pressed_color", OnAccent);
        b.AddThemeColorOverride("font_hover_pressed_color", OnAccent);
        b.AddThemeColorOverride("font_focus_color", Text);
        b.AddThemeColorOverride("font_disabled_color", TextMuted);
        b.FocusMode = Control.FocusModeEnum.All;
    }

    public static void StylePrimaryButton(Button b, int fontSize = TypeScale.Button, int paddingX = 18)
    {
        StyleBoxFlat normal = Box(Accent, Accent, 0, Radii.Small, paddingX, 0);
        StyleBoxFlat hover = Box(AccentAlt, AccentAlt, 0, Radii.Small, paddingX, 0);
        StyleBoxFlat disabled = Box(Fill(0.08f), Hairline, Borders.Thin, Radii.Small, paddingX, 0);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", hover);
        b.AddThemeStyleboxOverride("hover_pressed", hover);
        b.AddThemeStyleboxOverride("focus", FocusBox());
        b.AddThemeStyleboxOverride("disabled", disabled);
        b.AddThemeFontOverride("font", SansMedium);
        b.AddThemeFontSizeOverride("font_size", fontSize);
        b.AddThemeColorOverride("font_color", OnAccent);
        b.AddThemeColorOverride("font_hover_color", OnAccent);
        b.AddThemeColorOverride("font_pressed_color", OnAccent);
        b.AddThemeColorOverride("font_hover_pressed_color", OnAccent);
        b.AddThemeColorOverride("font_focus_color", OnAccent);
        b.AddThemeColorOverride("font_disabled_color", TextMuted);
        b.FocusMode = Control.FocusModeEnum.All;
    }

    public static void StyleOutlineButton(Button b, int fontSize = TypeScale.Label, int paddingX = 16)
    {
        StyleBoxFlat normal = Box(new Color(Accent.R, Accent.G, Accent.B, 0f), Accent, Borders.Focus, Radii.Panel, paddingX, 0);
        StyleBoxFlat hover = Box(Accent, Accent, Borders.Focus, Radii.Panel, paddingX, 0);
        StyleBoxFlat pressed = Box(new Color(Accent.R, Accent.G, Accent.B, 0.8f), Accent, Borders.Focus, Radii.Panel, paddingX, 0);
        StyleBoxFlat disabled = Box(new Color(0, 0, 0, 0), Hairline, Borders.Thin, Radii.Panel, paddingX, 0);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", pressed);
        b.AddThemeStyleboxOverride("hover_pressed", pressed);
        b.AddThemeStyleboxOverride("focus", FocusBox(Radii.Panel));
        b.AddThemeStyleboxOverride("disabled", disabled);
        b.AddThemeFontOverride("font", SansMedium);
        b.AddThemeFontSizeOverride("font_size", fontSize);
        b.AddThemeColorOverride("font_color", Accent);
        b.AddThemeColorOverride("font_hover_color", OnAccent);
        b.AddThemeColorOverride("font_pressed_color", OnAccent);
        b.AddThemeColorOverride("font_hover_pressed_color", OnAccent);
        b.AddThemeColorOverride("font_focus_color", Accent);
        b.AddThemeColorOverride("font_disabled_color", TextMuted);
        b.FocusMode = Control.FocusModeEnum.All;
    }

    public static void StyleGhostButton(Button b, int fontSize = TypeScale.Label)
    {
        var empty = new StyleBoxEmpty();
        StyleBoxFlat hover = Box(Fill(0.06f), Hairline, 0, Radii.Panel);
        b.AddThemeStyleboxOverride("normal", empty);
        b.AddThemeStyleboxOverride("hover", hover);
        b.AddThemeStyleboxOverride("pressed", hover);
        b.AddThemeStyleboxOverride("hover_pressed", hover);
        b.AddThemeStyleboxOverride("focus", FocusBox(Radii.Panel));
        b.AddThemeStyleboxOverride("disabled", empty);
        b.AddThemeFontOverride("font", SansMedium);
        b.AddThemeFontSizeOverride("font_size", fontSize);
        b.AddThemeColorOverride("font_color", TextMuted);
        b.AddThemeColorOverride("font_hover_color", Text);
        b.AddThemeColorOverride("font_pressed_color", Text);
        b.AddThemeColorOverride("font_hover_pressed_color", Text);
        b.AddThemeColorOverride("font_focus_color", Text);
        b.AddThemeColorOverride("font_disabled_color", new Color(TextMuted.R, TextMuted.G, TextMuted.B, 0.45f));
        b.FocusMode = Control.FocusModeEnum.All;
    }

    public static void StyleSwatchButton(Button b, Color color)
    {
        StyleBoxFlat normal = Box(color, new Color(Text.R, Text.G, Text.B, 0.35f), Borders.Focus, Radii.Pill);
        StyleBoxFlat pressed = Box(color, Accent, Borders.Focus, Radii.Pill);
        StyleBoxFlat focus = Box(color, AccentAlt, Borders.Focus, Radii.Pill);
        StyleBoxFlat disabled = Box(new Color(color.R, color.G, color.B, 0.4f), Hairline, Borders.Focus, Radii.Pill);
        b.AddThemeStyleboxOverride("normal", normal);
        b.AddThemeStyleboxOverride("hover", normal);
        b.AddThemeStyleboxOverride("pressed", pressed);
        b.AddThemeStyleboxOverride("hover_pressed", pressed);
        b.AddThemeStyleboxOverride("focus", focus);
        b.AddThemeStyleboxOverride("disabled", disabled);
        b.FocusMode = Control.FocusModeEnum.All;
    }

    /// <summary>Invisible button layer that makes a whole card clickable with a visible focus ring.</summary>
    public static void StyleHitTarget(Button hit, int radius = Radii.Card)
    {
        var empty = new StyleBoxEmpty();
        hit.AddThemeStyleboxOverride("normal", empty);
        hit.AddThemeStyleboxOverride("hover", empty);
        hit.AddThemeStyleboxOverride("pressed", empty);
        hit.AddThemeStyleboxOverride("focus", FocusBox(radius));
        hit.FocusMode = Control.FocusModeEnum.All;
    }

    // ---- fields and values ------------------------------------------------

    public static void StyleField(LineEdit edit)
    {
        StyleBoxFlat normal = Box(Fill(0.03f), Hairline, Borders.Thin, Radii.Small, 10, 0);
        StyleBoxFlat focus = Box(Fill(0.03f), AccentAlt, Borders.Thin, Radii.Small, 10, 0);
        edit.AddThemeStyleboxOverride("normal", normal);
        edit.AddThemeStyleboxOverride("focus", focus);
        edit.AddThemeFontOverride("font", Sans);
        edit.AddThemeColorOverride("font_color", Text);
        edit.AddThemeColorOverride("font_placeholder_color", TextMuted);
        edit.AddThemeColorOverride("caret_color", Accent);
        edit.AddThemeColorOverride("selection_color", new Color(Accent.R, Accent.G, Accent.B, 0.35f));
        edit.FocusMode = Control.FocusModeEnum.All;
    }

    public static void StyleSlider(HSlider slider)
    {
        StyleBoxFlat track = Box(Hairline, Hairline, 0, Radii.Small);
        track.ContentMarginTop = 3;
        track.ContentMarginBottom = 3;
        StyleBoxFlat fill = Box(Accent, Accent, 0, Radii.Small);
        fill.ContentMarginTop = 3;
        fill.ContentMarginBottom = 3;
        slider.AddThemeStyleboxOverride("slider", track);
        slider.AddThemeStyleboxOverride("grabber_area", fill);
        slider.AddThemeStyleboxOverride("grabber_area_highlight", fill);
        slider.AddThemeIconOverride("grabber", GrabberIcon(Text));
        slider.AddThemeIconOverride("grabber_highlight", GrabberIcon(AccentAlt));
        slider.AddThemeIconOverride("grabber_disabled", GrabberIcon(Hairline));
        slider.AddThemeStyleboxOverride("focus", FocusBox(Radii.Small));
        slider.FocusMode = Control.FocusModeEnum.All;
    }

    public static void StyleScrollbar(VScrollBar bar)
    {
        bar.CustomMinimumSize = new Vector2(Spacing.Md, 0);
        bar.AddThemeStyleboxOverride("scroll", Box(Fill(0.04f), Hairline, 0, 0));
        bar.AddThemeStyleboxOverride("grabber", Box(ScrollGrabber, Hairline, 0, 4));
        bar.AddThemeStyleboxOverride("grabber_highlight", Box(Accent, Accent, 0, 4));
        bar.AddThemeStyleboxOverride("grabber_pressed", Box(Accent, Accent, 0, 4));
    }

    // ---- surfaces, cards, badges -----------------------------------------

    public static void StyleCard(Panel card, bool selected)
    {
        StyleBoxFlat box = Box(
            selected ? Fill(0.07f) : Fill(0.03f),
            selected ? Accent : Fill(0.12f),
            selected ? Borders.Focus : Borders.Thin,
            Radii.Card);
        card.AddThemeStyleboxOverride("panel", box);
    }

    public static void StyleTrayPanel(Panel tray)
    {
        var box = new StyleBoxFlat { BgColor = Panel, BorderColor = Fill(0.1f), BorderWidthTop = Borders.Thin };
        tray.AddThemeStyleboxOverride("panel", box);
    }

    public static void StyleFloatingPanel(PanelContainer panel, Color? background = null, float alpha = 0.94f, int padX = Spacing.Lg, int padY = 10)
    {
        Color bg = background ?? Panel;
        StyleBoxFlat box = Box(new Color(bg.R, bg.G, bg.B, alpha), Hairline, Borders.Thin, Radii.Panel, padX, padY);
        box.ShadowColor = Elevation.Shadow;
        box.ShadowSize = 6;
        box.ShadowOffset = new Vector2(0f, 2f);
        panel.AddThemeStyleboxOverride("panel", box);
    }

    public static PanelContainer MakeBadge(out Label label, Color dotColor)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        StyleBoxFlat box = Box(new Color(Ink.R, Ink.G, Ink.B, 0.82f), Fill(0.2f), Borders.Thin, Radii.Pill, Spacing.Lg, Spacing.Sm);
        box.ContentMarginRight = 14;
        panel.AddThemeStyleboxOverride("panel", box);
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", Spacing.Md);
        panel.AddChild(row);
        row.AddChild(new ColorRect
        {
            Color = dotColor,
            CustomMinimumSize = new Vector2(7, 7),
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        });
        label = BodyLabel("LIVE PREVIEW", TypeScale.Caption, Text);
        row.AddChild(label);
        return panel;
    }

    // ---- style internals --------------------------------------------------

    public static StyleBoxFlat FocusBox(int radius = Radii.Small) =>
        Box(new Color(0, 0, 0, 0), AccentAlt, Borders.Focus, radius);

    private static Color Fill(float alpha) => new(Text.R, Text.G, Text.B, alpha);

    private static StyleBoxFlat Box(Color bg, Color border, int borderWidth, int radius, int padX = 0, int padY = 0)
    {
        var box = new StyleBoxFlat { BgColor = bg };
        if (borderWidth > 0)
        {
            box.BorderColor = border;
            box.SetBorderWidthAll(borderWidth);
        }
        if (radius > 0)
        {
            box.CornerRadiusTopLeft = radius;
            box.CornerRadiusTopRight = radius;
            box.CornerRadiusBottomLeft = radius;
            box.CornerRadiusBottomRight = radius;
        }
        box.ContentMarginLeft = padX;
        box.ContentMarginRight = padX;
        box.ContentMarginTop = padY;
        box.ContentMarginBottom = padY;
        return box;
    }

    private static Texture2D GrabberIcon(Color color)
    {
        var image = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8);
        image.Fill(Colors.Transparent);
        for (var y = 0; y < 16; y++)
        {
            for (var x = 0; x < 16; x++)
            {
                var dx = x - 7.5f;
                var dy = y - 7.5f;
                if (dx * dx + dy * dy <= 30f) image.SetPixel(x, y, color);
            }
        }
        return ImageTexture.CreateFromImage(image);
    }
}
