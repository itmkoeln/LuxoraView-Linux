using Avalonia.Controls;
using LuxoraView.Services;

namespace LuxoraView;

/// <summary>
/// Halbtransparentes Vollbild im Picasa-Stil auf dem aktuellen Bildschirm:
/// rahmenloses Vollbildfenster mit durchscheinendem Hintergrund (Fallback deckend ohne Compositor).
/// </summary>
public partial class FullscreenWindow : Window
{
    private bool _allowClose;

    public FullscreenWindow()
    {
        InitializeComponent();
        Loc.Apply(this);
    }

    public FullscreenWindow(Window owner) : this()
    {
        var screen = MonitorHelper.CurrentScreen(owner);
        if (screen != null)
        {
            Position = screen.Bounds.Position;
            double scale = screen.Scaling > 0 ? screen.Scaling : 1.0;
            Width = screen.Bounds.Width / scale;
            Height = screen.Bounds.Height / scale;
        }
        WindowState = WindowState.FullScreen;

        Closing += (_, e) =>
        {
            if (_allowClose) return;
            // Alt+F4 im Vollbild beendet LuxoraView (wie bei Picasa)
            e.Cancel = true;
            owner.Close();
        };
    }

    public void AllowClose() => _allowClose = true;
}
