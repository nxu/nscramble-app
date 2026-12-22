using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace NScramble;

public sealed partial class MainWindow : Window
{
    // Sizes in device-independent pixels, as the Mac app's window (App/Sources/MiniWindow.swift).
    private const int DefaultWidth = 1100, DefaultHeight = 640;
    private const int MinWidth = 640, MinHeight = 420;
    private const int MiniWidth = 400, MiniHeight = 200;

    private readonly AppModel model = new();
    /// <summary>The normal window's bounds while in mini mode, to return to.</summary>
    private RectInt32? normalBounds;

    public MainWindow()
    {
        InitializeComponent();
        // Content runs under the title bar, like the Mac's hidden title bar; the top strip drags.
        // (Kept on in mini mode too: switching it off later resets frame settings such as always-on-top.)
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        SizeAndCenter();
        ApplyMode();

        Screen.Model = model;
        model.MiniModeChanged += ApplyMode;
        model.Changed += RenderAppearance;
        RenderAppearance();
        Screen.WindowDragRequested += BeginDrag;
        var firstActivation = true;
        Activated += (_, e) =>
        {
            if (e.WindowActivationState == WindowActivationState.Deactivated)
            {
                // Don't leave a hold armed while another window has the keyboard.
                model.CancelHold();
                return;
            }
            if (firstActivation)
            {
                // Showing the window resets some of the frame settings made before it.
                firstActivation = false;
                ApplyMode();
            }
            Screen.Refocus();
        };
        Closed += (_, _) => model.Dispose();
    }

    private nint Handle => WinRT.Interop.WindowNative.GetWindowHandle(this);

    private double Scale => GetDpiForWindow(Handle) / 96.0;

    private OverlappedPresenter Presenter => (OverlappedPresenter)AppWindow.Presenter;

    private void SizeAndCenter()
    {
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var width = Math.Min((int)(DefaultWidth * Scale), area.Width);
        var height = Math.Min((int)(DefaultHeight * Scale), area.Height);
        AppWindow.MoveAndResize(new RectInt32(
            area.X + (area.Width - width) / 2, area.Y + (area.Height - height) / 2, width, height));
    }

    /// <summary>
    /// Mini: fixed 400 x 200, always on top, no title bar, top-left corner kept in place.
    /// Normal: resizable with a title bar, back where it was (or at the default size if it never was normal).
    /// Safe to call again in the same mode.
    /// </summary>
    private void ApplyMode()
    {
        var presenter = Presenter;
        if (model.IsMiniMode)
        {
            if (presenter.State == OverlappedPresenterState.Maximized)
            {
                presenter.Restore();
            }
            if (presenter.IsResizable)
            {
                // Coming from the normal window.
                normalBounds = new RectInt32(AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width, AppWindow.Size.Height);
            }
            TitleBar.Visibility = Visibility.Collapsed;
            presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
            presenter.PreferredMinimumWidth = null;
            presenter.PreferredMinimumHeight = null;
            presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
            ResizeContent(new SizeInt32((int)(MiniWidth * Scale), (int)(MiniHeight * Scale)));
        }
        else
        {
            TitleBar.Visibility = Visibility.Visible;
            presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: true);
            presenter.IsResizable = presenter.IsMaximizable = presenter.IsMinimizable = true;
            presenter.IsAlwaysOnTop = false;
            presenter.PreferredMinimumWidth = (int)(MinWidth * Scale);
            presenter.PreferredMinimumHeight = (int)(MinHeight * Scale);
            if (normalBounds is { } bounds)
            {
                AppWindow.MoveAndResize(bounds);
                normalBounds = null;
            }
            else if (AppWindow.Size.Width < MinWidth * Scale || AppWindow.Size.Height < MinHeight * Scale)
            {
                // E.g. launched in mini mode: grow to the default size, top-left corner in place.
                AppWindow.Resize(new SizeInt32((int)(DefaultWidth * Scale), (int)(DefaultHeight * Scale)));
            }
        }
        UpdateTitleBarInsets();
        Screen.Refocus();
    }

    private AppearanceMode? renderedAppearance;

    /// <summary>Applies the appearance setting to the content and the caption buttons; hides its button while timing.</summary>
    private void RenderAppearance()
    {
        var mode = model.Appearance;
        if (mode != renderedAppearance)
        {
            renderedAppearance = mode;
            Root.RequestedTheme = mode.ElementTheme();
            AppWindow.TitleBar.PreferredTheme = mode.TitleBarTheme();
            AppearanceIcon.Glyph = mode.Glyph();
            ToolTipService.SetToolTip(AppearanceButton, $"Appearance: {mode.Title()}");
        }
        var timing = model.IsTiming;
        AppearanceButton.Opacity = timing ? 0 : 1;
        AppearanceButton.IsHitTestVisible = !timing;
    }

    private void AppearanceButton_Click(object sender, RoutedEventArgs e)
    {
        model.Appearance = model.Appearance.Next();
        Screen.Refocus();
    }

    /// <summary>
    /// Keeps the appearance button left of the caption buttons, and the drag strip clear of both
    /// (in mini mode there are no caption buttons: the button sits in the corner).
    /// </summary>
    private void UpdateTitleBarInsets()
    {
        var captions = model.IsMiniMode ? 4 : AppWindow.TitleBar.RightInset / Scale;
        AppearanceButton.Margin = new Thickness(0, 0, captions, 0);
        TitleBar.Margin = new Thickness(0, 0, captions + AppearanceButton.Width, 0);
    }

    private void Root_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateTitleBarInsets();

    /// <summary>
    /// Makes the content area exactly <paramref name="size"/>. With content extended into the (hidden) title bar,
    /// the frame change settles after this returns and the old caption strip joins the client area, so size it,
    /// then correct by the difference once that has happened.
    /// </summary>
    private void ResizeContent(SizeInt32 size)
    {
        AppWindow.ResizeClient(size);
        DispatcherQueue.TryEnqueue(() =>
        {
            var client = AppWindow.ClientSize;
            if (model.IsMiniMode && (client.Width != size.Width || client.Height != size.Height))
            {
                AppWindow.Resize(new SizeInt32(
                    AppWindow.Size.Width + size.Width - client.Width, AppWindow.Size.Height + size.Height - client.Height));
            }
        });
    }

    /// <summary>Lets the window follow the pointer, as dragging a title bar would.</summary>
    private void BeginDrag()
    {
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, HTCAPTION, 0);
    }

    private const uint WM_NCLBUTTONDOWN = 0x00A1;
    private const nint HTCAPTION = 2;

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    [DllImport("user32.dll")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint hwnd, uint message, nint wParam, nint lParam);
}
