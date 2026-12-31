using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using LazyControl.Core;
using Microsoft.Win32;
using Screen = System.Windows.Forms.Screen;

namespace LazyControl;

public partial class NoticeWindow : Window
{
    private const int IconSide = 36;
    private const double TitleHeight = 40;
    private const double TextHeight = 60;
    private const string ButtonStyle = "CardButton";
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan FadeTime = TimeSpan.FromMilliseconds(220);
    private static readonly Brush Face = Solid(0xF5, 0x17, 0x17, 0x1F);
    private static readonly Brush Edge = Solid(0x40, 0xFF, 0xFF, 0xFF);
    private static readonly Brush Soft = Solid(0xFF, 0xC9, 0xC4, 0xDC);
    private static readonly Brush Accent = Solid(0xFF, 0x7A, 0x5C, 0xF0);
    private readonly NoticeCenter _center;
    private readonly Func<Texts> _texts;
    private readonly DispatcherTimer _check = new() { Interval = CheckInterval };
    private readonly NoticeCards _cards = new(TimeProvider.System);
    private readonly Dictionary<NoticeCard, Border> _shown = [];
    private PassiveWindow? _passive;

    public NoticeWindow(NoticeCenter center, Func<Texts> texts)
    {
        InitializeComponent();
        _center = center;
        _texts = texts;
        _check.Tick += (_, _) => Refresh();
        SourceInitialized += (_, _) => _passive = new(this, takesPointer: true);
        SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    public void Present(NoticeCard card)
    {
        if (!_cards.Add(card)) return;
        if (!IsVisible) Show();
        Draw();
        _check.Start();
        if (_shown.TryGetValue(card, out var view)) Announce(view);
    }

    public void Refresh()
    {
        if (_center.IsHeldBack) _cards.Clear();
        _cards.Renew(card => _center.Sharing.In.Find(card.Address, card.Notice.Id));
        _cards.RemoveOver();
        Draw();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Dispatcher.BeginInvoke(Place);
    }

    protected override void OnClosing(CancelEventArgs e) => e.Cancel = true;

    protected override void OnClosed(EventArgs e)
    {
        _check.Stop();
        SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
        _passive?.Dispose();
        _passive = null;
        base.OnClosed(e);
    }

    private void Draw()
    {
        var now = _cards.Shown;
        var gone = _shown.Keys.Except(now).ToList();
        foreach (var card in gone)
            if (_shown.Remove(card, out var view)) Cards.Children.Remove(view);
        for (var i = 0; i < now.Count; i++)
        {
            var card = now[i];
            if (_shown.ContainsKey(card)) continue;
            var view = Build(card);
            _shown[card] = view;
            Cards.Children.Insert(i, view);
            var isNew = !gone.Exists(old => old.IsFor(card.Address, card.Notice.Id));
            if (isNew && SystemParameters.ClientAreaAnimation) view.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, FadeTime));
        }
        if (now.Count > 0) return;
        _check.Stop();
        _cards.Hold(false);
        Hide();
    }

    public Border Build(NoticeCard card)
    {
        var notice = card.Notice;
        var texts = _texts();
        var words = new StackPanel { Margin = new(12, 0, 0, 0) };
        var app = Line(notice.App, Soft, 12, FontWeights.SemiBold);
        words.Children.Add(app);
        words.Children.Add(Line(texts.Format("notices.from", card.Device), Soft, 12, FontWeights.Normal));
        if (notice.Title is { } title) words.Children.Add(Block(title, 14, FontWeights.SemiBold, TitleHeight));
        if (notice.Text is { } text) words.Children.Add(Block(text, 13, FontWeights.Normal, TextHeight));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 10, 0, 0) };
        if (notice.Reply) buttons.Children.Add(CardButton(texts["notices.reply"], card, () => _center.Request(card.Address, notice.Id)));
        buttons.Children.Add(CardButton(texts["notices.dismiss"], card, () => _center.Sharing.In.Dismiss(card.Address, notice.Id)));
        var head = new DockPanel();
        var picture = Picture(card);
        DockPanel.SetDock(picture, Dock.Left);
        head.Children.Add(picture);
        head.Children.Add(words);
        var all = new StackPanel();
        all.Children.Add(head);
        all.Children.Add(buttons);
        var view = new Border
        {
            Child = all, Padding = new(14), Margin = new(0, 8, 0, 0), CornerRadius = new(14), Background = Face, BorderBrush = Edge, BorderThickness = new(1)
        };
        AutomationProperties.SetLiveSetting(app, AutomationLiveSetting.Polite);
        AutomationProperties.SetName(app, string.Join(". ", new[] { notice.App, texts.Format("notices.from", card.Device), notice.Title, notice.Text }.OfType<string>()));
        return view;
    }

    private Button CardButton(string label, NoticeCard card, Action act)
    {
        var button = new Button { Content = label, Style = (Style)Resources[ButtonStyle] };
        AutomationProperties.SetName(button, $"{label}: {card.Notice.App}");
        button.Click += (_, _) =>
        {
            _cards.Remove(card.Address, card.Notice.Id);
            Draw();
            act();
        };
        return button;
    }

    private Border Picture(NoticeCard card)
    {
        var picture = new Border { Width = IconSide, Height = IconSide, CornerRadius = new(10), VerticalAlignment = VerticalAlignment.Top, Background = Accent };
        if (Decode(_center.Sharing.PictureOf(card.Address, card.Notice.Icon)) is { } icon)
        {
            picture.Background = null;
            picture.Child = new Image { Source = icon };
        }
        else
        {
            picture.Child = new TextBlock
            {
                Text = System.Globalization.StringInfo.GetNextTextElement(card.Notice.App), Foreground = Brushes.White, FontSize = 16, FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
        }
        return picture;
    }

    private static BitmapSource? Decode(byte[]? png)
    {
        if (png is null) return null;
        try
        {
            return BitmapFrame.Create(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static TextBlock Line(string text, Brush color, double size, FontWeight weight) =>
        new() { Text = text, Foreground = color, FontSize = size, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis };

    private static TextBlock Block(string text, double size, FontWeight weight, double height) => new()
    {
        Text = text, Foreground = Brushes.White, FontSize = size, FontWeight = weight, MaxHeight = height, Margin = new(0, 4, 0, 0),
        TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = 20, LineStackingStrategy = LineStackingStrategy.BlockLineHeight
    };

    private static SolidColorBrush Solid(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static void Announce(Border view)
    {
        if (view is { Child: StackPanel { Children: [DockPanel { Children: [_, StackPanel { Children: [TextBlock spoken, ..] }] }, ..] } })
            UIElementAutomationPeer.CreatePeerForElement(spoken).RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void Place()
    {
        if (_passive is null || Screen.PrimaryScreen is not { } screen) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        var area = screen.WorkingArea;
        _passive.MoveTo(area.Right - (int)Math.Ceiling(ActualWidth * dpi.DpiScaleX), area.Bottom - (int)Math.Ceiling(ActualHeight * dpi.DpiScaleY));
    }

    private void OnPointerIn(object sender, MouseEventArgs e) => _cards.Hold(true);

    private void OnPointerOut(object sender, MouseEventArgs e) => _cards.Hold(false);

    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Place();

    private void OnDisplayChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(Place);
}
