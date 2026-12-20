using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Volt;

static class BrowserTheme
{
    public static bool IsTaskbarDarkMode()
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                if (key?.GetValue("SystemUsesLightTheme") is int systemLight)
                    return systemLight == 0;
                if (key?.GetValue("AppsUseLightTheme") is int appsLight)
                    return appsLight == 0;
            }
            catch { }
            return false;
        }

        return IsSystemDarkMode();
    }

    public static bool IsSystemDarkMode()
    {
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
                if (key?.GetValue("SystemUsesLightTheme") is int systemLight)
                    return systemLight == 0;
                if (key?.GetValue("AppsUseLightTheme") is int appsLight)
                    return appsLight == 0;
            }
            catch { }
            return false;
        }

        if (OperatingSystem.IsLinux())
        {
            try
            {
                string? gtkTheme = Environment.GetEnvironmentVariable("GTK_THEME");
                if (!string.IsNullOrEmpty(gtkTheme) && gtkTheme.Contains("dark", StringComparison.OrdinalIgnoreCase))
                    return true;

                using var proc = Process.Start(new ProcessStartInfo
                {
                    FileName = "gsettings",
                    Arguments = "get org.gnome.desktop.interface color-scheme",
                    RedirectStandardOutput = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                });
                if (proc is not null && proc.WaitForExit(300))
                {
                    string output = proc.StandardOutput.ReadToEnd();
                    if (output.Contains("prefer-dark", StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            catch { }
            return false;
        }

        return false;
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void ApplyTitleBar(Form form, bool dark)
    {
        void SetAttr()
        {
            if (!form.IsHandleCreated) return;
            int value = dark ? 1 : 0;
            if (DwmSetWindowAttribute(form.Handle, 20, ref value, sizeof(int)) != 0)
                DwmSetWindowAttribute(form.Handle, 19, ref value, sizeof(int));
        }

        if (form.IsHandleCreated) SetAttr();
        else form.HandleCreated += (_, _) => SetAttr();
    }
    sealed record Original(Color Back, Color Fore, Color Border);
    static readonly ConditionalWeakTable<Control, Original> originals = new();
    public static Color Background => Color.FromArgb(24, 30, 39);
    public static Color Surface => Color.FromArgb(35, 43, 54);
    public static Color Text => Color.FromArgb(229, 236, 244);
    public static void Apply(Control control, bool dark)
    {
        if (control is BrowserView) return;
        if (control is ChromeButton painted) painted.DarkTheme=dark;
        if (control is BrowserTabsHeader headerState) headerState.Dark=dark;
        if (control is HomePage homeState) homeState.Dark=dark;
        var original = originals.GetValue(control, c => new(c.BackColor, c.ForeColor,
            c is Button b ? b.FlatAppearance.BorderColor : Color.Empty));
        bool chrome = Equals(control.Tag,"chrome") || control is BrowserTabsHeader;
        bool surface = Equals(control.Tag,"surface") || control is TextBox;
        control.BackColor = dark ? original.Back.A == 0 ? Color.Transparent
            : Equals(control.Tag,"search") ? Color.FromArgb(24,31,41) : chrome ? Background : surface ? Surface : control is ChromeButton ? Color.FromArgb(29,37,49) : Background
            : chrome ? Color.FromArgb(239,244,248) : surface ? Color.White : original.Back;
        control.ForeColor = dark ? Text : original.Fore;
        if (control is Button button) button.FlatAppearance.BorderColor = dark ? Color.FromArgb(70, 86, 104) : original.Border;
        if (control is BrowserTabsHeader header) header.Dark = dark;
        if (control is HomePage home) home.Dark = dark;
        foreach (Control child in control.Controls) Apply(child, dark);
        control.Invalidate();
    }
}

sealed class DarkMenuColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => BrowserTheme.Surface;
    public override Color ImageMarginGradientBegin => BrowserTheme.Surface;
    public override Color ImageMarginGradientMiddle => BrowserTheme.Surface;
    public override Color ImageMarginGradientEnd => BrowserTheme.Surface;
    public override Color MenuBorder => Color.FromArgb(70, 86, 104);
    public override Color MenuItemSelected => Color.FromArgb(61, 78, 99);
    public override Color MenuItemBorder => Color.FromArgb(84, 111, 142);
    public override Color CheckBackground => Color.FromArgb(61, 78, 99);
    public override Color CheckSelectedBackground => Color.FromArgb(61, 78, 99);
}
