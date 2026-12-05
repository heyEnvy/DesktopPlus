namespace DuskBar.Launcher;

/// <summary>
/// Settings pages and classic system tools the launcher can find by name or by what they control
/// ("wallpaper" finds Background, "uninstall" finds Installed apps).
/// </summary>
internal static class SettingsCatalog
{
    /// <summary>Launch path that opens DuskBar's own settings window.</summary>
    public const string DuskBarSettings = "duskbar:settings";

    public static readonly IReadOnlyList<LauncherApp> Pages =
    [
        Page("Taskbar settings (DuskBar)", DuskBarSettings, "duskbar", "taskbar", "bar", "theme", "themes", "dock", "glass"),
        Page("Taskbar settings (Windows)", "ms-settings:taskbar", "taskbar"),
        Page("Start settings (Windows)", "ms-settings:personalization-start", "start menu"),

        // System
        Page("Display settings", "ms-settings:display", "screen", "monitor", "resolution", "brightness", "scale", "scaling", "hdr", "refresh rate", "orientation"),
        Page("Night light", "ms-settings:nightlight", "blue light", "warm"),
        Page("Graphics settings", "ms-settings:display-advancedgraphics", "gpu", "graphics card", "gpu scheduling", "hardware accelerated"),
        Page("Sound settings", "ms-settings:sound", "audio", "volume", "speakers", "headphones", "microphone", "mic", "output", "input"),
        Page("Volume mixer", "ms-settings:apps-volume", "app volume", "mixer"),
        Page("Sound control panel", "mmsys.cpl", "playback devices", "recording devices", "audio devices"),
        Page("Notifications", "ms-settings:notifications", "alerts", "do not disturb"),
        Page("Focus", "ms-settings:focus", "do not disturb", "focus assist"),
        Page("Power & battery", "ms-settings:powersleep", "power", "sleep", "battery", "energy", "screen timeout"),
        Page("Power options", "powercfg.cpl", "power plan", "high performance"),
        Page("Storage", "ms-settings:storagesense", "disk space", "storage sense", "free up space", "drives"),
        Page("Multitasking", "ms-settings:multitasking", "snap", "snap layouts", "alt tab", "virtual desktops"),
        Page("Clipboard", "ms-settings:clipboard", "clipboard history", "copy paste"),
        Page("Remote desktop", "ms-settings:remotedesktop", "rdp"),
        Page("About this PC", "ms-settings:about", "pc name", "rename pc", "specs", "system info", "windows version", "device specifications"),
        Page("Activation", "ms-settings:activation", "product key", "license"),
        Page("Recovery", "ms-settings:recovery", "reset this pc", "reset", "advanced startup"),
        Page("Troubleshoot", "ms-settings:troubleshoot", "troubleshooter", "fix problems"),
        Page("For developers", "ms-settings:developers", "developer mode", "end task"),

        // Devices
        Page("Bluetooth & devices", "ms-settings:bluetooth", "bluetooth", "devices", "pair", "headset", "controller"),
        Page("Printers & scanners", "ms-settings:printers", "printer", "scanner", "print"),
        Page("Mouse settings", "ms-settings:mousetouchpad", "cursor speed", "pointer speed", "scroll", "mouse"),
        Page("Touchpad", "ms-settings:devices-touchpad", "trackpad", "gestures"),
        Page("Typing", "ms-settings:typing", "autocorrect", "spell check", "keyboard"),
        Page("AutoPlay", "ms-settings:autoplay"),
        Page("USB", "ms-settings:usb"),

        // Network
        Page("Network & internet", "ms-settings:network", "internet", "ethernet", "network"),
        Page("Wi-Fi", "ms-settings:network-wifi", "wifi", "wireless", "wlan"),
        Page("VPN", "ms-settings:network-vpn"),
        Page("Proxy", "ms-settings:network-proxy"),
        Page("Airplane mode", "ms-settings:network-airplanemode", "flight mode"),
        Page("Mobile hotspot", "ms-settings:network-mobilehotspot", "hotspot", "tethering"),
        Page("Network connections", "ncpa.cpl", "adapter", "network adapter", "ipv4", "dns"),

        // Personalization
        Page("Personalization", "ms-settings:personalization", "customize"),
        Page("Background", "ms-settings:personalization-background", "wallpaper", "desktop background"),
        Page("Colors", "ms-settings:personalization-colors", "accent color", "dark mode", "light mode", "transparency effects"),
        Page("Themes", "ms-settings:themes", "windows theme", "desktop icons"),
        Page("Lock screen", "ms-settings:lockscreen", "lockscreen"),
        Page("Fonts", "ms-settings:fonts", "font"),

        // Apps
        Page("Installed apps", "ms-settings:appsfeatures", "uninstall", "remove app", "programs", "apps"),
        Page("Default apps", "ms-settings:defaultapps", "default browser", "open with", "file associations"),
        Page("Startup apps", "ms-settings:startupapps", "startup", "autostart", "run at startup"),
        Page("Optional features", "ms-settings:optionalfeatures", "windows features"),
        Page("Programs and Features", "appwiz.cpl", "uninstall", "programs"),

        // Accounts, time, language
        Page("Your info", "ms-settings:yourinfo", "account", "profile picture", "microsoft account"),
        Page("Sign-in options", "ms-settings:signinoptions", "password", "pin", "windows hello", "fingerprint", "face"),
        Page("Email & accounts", "ms-settings:emailandaccounts", "email"),
        Page("Date & time", "ms-settings:dateandtime", "clock", "time zone", "timezone", "date"),
        Page("Language & region", "ms-settings:regionlanguage", "language", "region", "keyboard layout", "input language"),

        // Gaming
        Page("Game Mode", "ms-settings:gaming-gamemode", "gaming", "games"),
        Page("Game Bar", "ms-settings:gaming-gamebar", "xbox game bar", "gaming"),
        Page("Captures", "ms-settings:gaming-gamedvr", "game recording", "game dvr", "clips"),

        // Accessibility
        Page("Accessibility", "ms-settings:easeofaccess", "ease of access"),
        Page("Text size", "ms-settings:easeofaccess-display", "font size", "bigger text"),
        Page("Mouse pointer and touch", "ms-settings:easeofaccess-mousepointer", "cursor size", "cursor color", "pointer size"),
        Page("Narrator", "ms-settings:easeofaccess-narrator", "screen reader"),
        Page("Magnifier", "ms-settings:easeofaccess-magnifier", "zoom"),

        // Privacy and security
        Page("Privacy & security", "ms-settings:privacy", "privacy", "permissions"),
        Page("Microphone access", "ms-settings:privacy-microphone", "microphone privacy", "mic permission"),
        Page("Camera access", "ms-settings:privacy-webcam", "camera privacy", "webcam"),
        Page("Location", "ms-settings:privacy-location", "gps"),
        Page("Windows Security", "windowsdefender:", "antivirus", "virus", "firewall", "defender", "security"),
        Page("Windows Update", "ms-settings:windowsupdate", "update", "updates", "check for updates"),

        // Classic tools
        Page("Control Panel", "control.exe"),
        Page("Device Manager", "devmgmt.msc", "drivers", "hardware"),
        Page("Disk Management", "diskmgmt.msc", "partitions", "format drive"),
        Page("Advanced system settings", "SystemPropertiesAdvanced.exe", "environment variables", "path", "virtual memory", "page file", "performance options"),
        Page("Services", "services.msc"),
        Page("Task Scheduler", "taskschd.msc", "scheduled tasks"),
        Page("Event Viewer", "eventvwr.msc", "logs"),
        Page("System Configuration", "msconfig.exe", "msconfig", "boot options", "safe mode"),
    ];

    private static LauncherApp Page(string name, string launchPath, params string[] keywords) =>
        new(name, launchPath, null, keywords);
}
