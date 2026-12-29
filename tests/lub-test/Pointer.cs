using System.Runtime.InteropServices;

namespace LubTest;

/// <summary>The mouse of a PrivateDisplay: moved and pressed as a hand would (XTest), and where its cursor is.</summary>
public sealed class Pointer : IDisposable
{
    private readonly nint _display;

    /// <summary>Whether this machine has the libraries that this and the hidden cursor of SDL (XInput2) need.</summary>
    public static bool Works { get; } = OperatingSystem.IsLinux() && new[] { X11, XTest, "libXi.so.6" }.All(library => NativeLibrary.TryLoad(library, out _));

    public Pointer(PrivateDisplay display)
    {
        _display = XOpenDisplay(display.Name);
        if (_display == 0) throw new TestFailed("cannot open the display " + display.Name);
    }

    public void MoveTo(int x, int y) => Sent(XTestFakeMotionEvent(_display, -1, x, y, 0));

    public void MoveBy(int x, int y) => Sent(XTestFakeRelativeMotionEvent(_display, x, y, 0));

    /// <summary>Presses a button and lets it go (1 is the left one, 3 the right one).</summary>
    public void Click(uint button = 1)
    {
        Sent(XTestFakeButtonEvent(_display, button, 1, 0));
        Sent(XTestFakeButtonEvent(_display, button, 0, 0));
    }

    /// <summary>The window under the cursor.</summary>
    public nint Window => Asked(XDefaultRootWindow(_display)).Window;

    /// <summary>Where the cursor is on the display.</summary>
    public (int X, int Y) At => Asked(XDefaultRootWindow(_display)).At;

    /// <summary>Where the cursor is in a window.</summary>
    public (int X, int Y) In(nint window) => Asked(window).At;

    public void Resize(nint window, uint width, uint height) => Sent(XResizeWindow(_display, window, width, height));

    /// <summary>Gives the keyboard to a window, or with 1 to the root window, so that no window of a program has it.</summary>
    public void Focus(nint window) => Sent(XSetInputFocus(_display, window, 1, 0));

    public void Dispose() => _ = XCloseDisplay(_display);

    private ((int, int) At, nint Window) Asked(nint window)
    {
        _ = XQueryPointer(_display, window, out _, out var child, out _, out _, out var x, out var y, out _);
        return ((x, y), child);
    }

    private void Sent(int status)
    {
        if (status == 0) throw new TestFailed("the X server took no input");
        _ = XSync(_display, 0);
    }

    private const string X11 = "libX11.so.6", XTest = "libXtst.so.6";

    [DllImport(X11)] private static extern nint XOpenDisplay(string name);
    [DllImport(X11)] private static extern int XCloseDisplay(nint display);
    [DllImport(X11)] private static extern nint XDefaultRootWindow(nint display);
    [DllImport(X11)] private static extern int XSync(nint display, int discard);
    [DllImport(X11)] private static extern int XQueryPointer(nint display, nint window, out nint root, out nint child, out int rootX, out int rootY, out int x, out int y, out uint mask);
    [DllImport(X11)] private static extern int XResizeWindow(nint display, nint window, uint width, uint height);
    [DllImport(X11)] private static extern int XSetInputFocus(nint display, nint focus, int revertTo, nint time);
    [DllImport(XTest)] private static extern int XTestFakeMotionEvent(nint display, int screen, int x, int y, nuint delay);
    [DllImport(XTest)] private static extern int XTestFakeRelativeMotionEvent(nint display, int x, int y, nuint delay);
    [DllImport(XTest)] private static extern int XTestFakeButtonEvent(nint display, uint button, int down, nuint delay);
}
