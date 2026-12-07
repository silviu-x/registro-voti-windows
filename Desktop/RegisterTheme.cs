using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace RegistroVoti;

internal sealed partial class RegisterWindow
{
    private static Color seed = Color.FromArgb(255, 0x33, 0x78, 0xAE);
    private static readonly Symbol[] SectionIcons =
        [Symbol.Home, Symbol.List, Symbol.Accept, Symbol.Calendar, Symbol.Add, Symbol.Setting];

    private static Color Tone(double amount)
    {
        int target = amount >= 0 ? 255 : 0;
        byte Channel(byte value) => (byte)Math.Round(value + (target - value) * Math.Abs(amount));
        return Color.FromArgb(255, Channel(seed.R), Channel(seed.G), Channel(seed.B));
    }
    private static Color Mix(Color from, Color to, double amount)
    {
        byte Channel(byte start, byte end) => (byte)Math.Round(start + (end - start) * amount);
        return Color.FromArgb(255, Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }

    private static SolidColorBrush Surface => new(Tone(dark ? -.49 : .84));
    private static SolidColorBrush Variant => new(Tone(dark ? -.34 : .70));
    private static SolidColorBrush Ink => new(Tone(dark ? .95 : -.76));
    private static SolidColorBrush SecondaryInk => new(Tone(dark ? .77 : -.57));
    private static SolidColorBrush Accent => new(Tone(dark ? .65 : -.38));
    private static SolidColorBrush OnAccent => new(dark ? Tone(-.78) : Color.FromArgb(255, 255, 255, 255));
    private static SolidColorBrush Container => new(Tone(dark ? -.40 : .75));

    private static Button Button(string text, bool primary = false) => new()
    {
        Content = text,
        Background = primary ? Accent : Variant,
        Foreground = primary ? OnAccent : Accent,
        BorderBrush = new SolidColorBrush(Tone(dark ? .32 : -.15)),
        BorderThickness = new(1),
        CornerRadius = new(12),
        MinHeight = 48,
        Padding = new(16, 8, 16, 8),
        FontSize = 14 * (1 + .15 * textScale),
        FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
    };

    private static TextBlock Text(string value, double size) => new()
    {
        Text = value, FontSize = size * (1 + .15 * textScale),
        TextWrapping = TextWrapping.Wrap, Foreground = Ink
    };

    private static Border Card(StackPanel panel) => new()
    {
        Background = Surface, CornerRadius = new(22), Padding = new(16), Child = panel,
        BorderBrush = new SolidColorBrush(Tone(dark ? -.21 : .55)), BorderThickness = new(1)
    };

    private void ApplyAppearance()
    {
        seed = palette switch
        {
            "Bosco" => Color.FromArgb(255, 0x29, 0x83, 0x61),
            "Prugna" => Color.FromArgb(255, 0x99, 0x54, 0x9C),
            "Tramonto" => Color.FromArgb(255, 0xC6, 0x66, 0x3C),
            _ => Color.FromArgb(255, 0x33, 0x78, 0xAE)
        };
        layout.RequestedTheme = dark ? ElementTheme.Dark : ElementTheme.Light;
        var top = Tone(dark ? -.72 : .91);
        titleStrip.Background = new SolidColorBrush(top);
        var caption = Text("Registro Voti", 12);
        caption.VerticalAlignment = VerticalAlignment.Center;
        titleStrip.Child = caption;
        layout.Background = new LinearGradientBrush
        {
            StartPoint = new(0, 0), EndPoint = new(0, 1),
            GradientStops = { new() { Color = top, Offset = 0 }, new() { Color = Tone(dark ? -.41 : .64), Offset = 1 } }
        };
        if (!AppWindowTitleBar.IsCustomizationSupported()) return;
        var title = AppWindow.TitleBar;
        title.ButtonBackgroundColor = Microsoft.UI.Colors.Transparent;
        title.ForegroundColor = title.ButtonForegroundColor = Ink.Color;
        title.ButtonInactiveBackgroundColor = Microsoft.UI.Colors.Transparent;
        title.InactiveForegroundColor = title.ButtonInactiveForegroundColor = SecondaryInk.Color;
        title.ButtonHoverBackgroundColor = Container.Color;
        title.ButtonHoverForegroundColor = Ink.Color;
        title.ButtonPressedBackgroundColor = Accent.Color;
        title.ButtonPressedForegroundColor = OnAccent.Color;
    }

    private Border Navigation()
    {
        var tabs = new Grid { MinWidth = Sections.Length * 66 * (1 + .15 * textScale) };
        for (int index = 0; index < Sections.Length; index++)
        {
            string item = Sections[index];
            bool selected = item == section;
            tabs.ColumnDefinitions.Add(new() { Width = new(1, GridUnitType.Star) });
            var label = Text(item, 11);
            label.Foreground = selected ? Accent : SecondaryInk;
            label.TextAlignment = TextAlignment.Center;
            var tab = Button(item);
            tab.Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent);
            tab.BorderThickness = new(0);
            tab.Padding = new(3, 4, 3, 4);
            tab.HorizontalAlignment = HorizontalAlignment.Stretch;
            tab.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var content = Column(3);
            content.Children.Add(new Border
            {
                Width = 55, Height = 29, CornerRadius = new(15),
                Background = selected ? Container : null,
                Child = new SymbolIcon(SectionIcons[index]) { Foreground = label.Foreground }
            });
            content.Children.Add(label);
            tab.Content = content;
            BindNavigation(tab, item, selected);
            Grid.SetColumn(tab, index);
            tabs.Children.Add(tab);
        }
        var scroll = new ScrollViewer
        {
            HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = tabs
        };
        scroll.SizeChanged += (_, args) => tabs.Width = Math.Max(tabs.MinWidth, args.NewSize.Width);
        return new Border
        {
            Background = new SolidColorBrush(Tone(dark ? -.39 : .90)),
            CornerRadius = new(20, 20, 0, 0), Padding = new(8, 4, 8, 4),
            Child = scroll
        };
    }

    private Border NavigationRail()
    {
        var links = Column(8);
        var brand = Text("Registro Voti", 19);
        brand.FontWeight = Microsoft.UI.Text.FontWeights.Bold;
        brand.Margin = new(8, 6, 8, 18);
        links.Children.Add(brand);
        for (int index = 0; index < Sections.Length; index++)
        {
            string item = Sections[index];
            bool selected = item == section;
            var tab = Button(item, primary: selected);
            tab.Resources["ButtonBackgroundPointerOver"] = selected ? Accent : Container;
            tab.Resources["ButtonBackgroundPressed"] = selected ? Accent : Variant;
            tab.BorderThickness = new(0);
            tab.HorizontalAlignment = HorizontalAlignment.Stretch;
            tab.HorizontalContentAlignment = HorizontalAlignment.Left;
            var content = Row();
            content.Children.Add(new SymbolIcon(SectionIcons[index]) { Foreground = tab.Foreground });
            var label = Text(item, 14);
            label.Foreground = tab.Foreground;
            label.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(label);
            tab.Content = content;
            BindNavigation(tab, item, selected);
            links.Children.Add(tab);
        }
        return new Border
        {
            Background = new SolidColorBrush(Tone(dark ? -.64 : .88)),
            BorderBrush = Variant, BorderThickness = new(0, 0, 1, 0), Padding = new(12, 12, 12, 8),
            Child = new ScrollViewer { Content = links }
        };
    }

    private void BindNavigation(Button tab, string item, bool selected)
    {
        AutomationProperties.SetName(tab, item);
        AutomationProperties.SetItemStatus(tab, selected ? "Selezionato" : "");
        tab.Click += (_, _) => { section = item; Render(); };
    }
}
