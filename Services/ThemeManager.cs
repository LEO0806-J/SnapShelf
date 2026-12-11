using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using MediaColor = System.Windows.Media.Color;

namespace SnapShelf.Services;

public enum ThemePreference
{
    System,
    Light,
    Dark
}

public static class ThemeManager
{
    private const string SettingsKeyPath = @"Software\SnapShelf";
    private const string ThemeValueName = "ThemeMode";
    private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    public static ThemePreference LoadPreference()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(SettingsKeyPath, writable: false);
            if (key?.GetValue(ThemeValueName) is string raw &&
                Enum.TryParse<ThemePreference>(raw, ignoreCase: true, out var pref))
            {
                return pref;
            }
        }
        catch
        {
            // Fall back to System
        }

        return ThemePreference.System;
    }

    public static void SavePreference(ThemePreference preference)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(SettingsKeyPath, writable: true);
            key?.SetValue(ThemeValueName, preference.ToString());
        }
        catch
        {
            // Ignore registry write error
        }
    }

    public static bool IsSystemLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath, writable: false);
            if (key?.GetValue("AppsUseLightTheme") is int value)
                return value != 0;
        }
        catch
        {
            // Default to light
        }

        return true;
    }

    public static bool ResolveIsLight(ThemePreference preference) => preference switch
    {
        ThemePreference.Light => true,
        ThemePreference.Dark => false,
        _ => IsSystemLightTheme()
    };

    public static void ApplyTheme(ThemePreference preference)
    {
        var resources = System.Windows.Application.Current?.Resources;
        if (resources == null)
            return;

        bool isLight = ResolveIsLight(preference);

        if (isLight)
        {
            SetBrush(resources, "ShelfBgBrush", 0xB8, 0xF6, 0xF8, 0xFC);
            SetBrush(resources, "ShelfBorderBrush", 0xCC, 0xFF, 0xFF, 0xFF);
            SetBrush(resources, "CardBgBrush", 0xFF, 0xFF, 0xFF, 0xFF);
            SetBrush(resources, "CardBorderBrush", 0xFF, 0xDC, 0xE2, 0xEC);
            SetBrush(resources, "ThumbBgBrush", 0xFF, 0xF2, 0xF4, 0xF8);
            SetBrush(resources, "TextPrimaryBrush", 0xFF, 0x1A, 0x1D, 0x24);
            SetBrush(resources, "TextSecondaryBrush", 0xFF, 0x3B, 0x43, 0x54);
            SetBrush(resources, "TextMutedBrush", 0xFF, 0x6E, 0x78, 0x8C);
            SetBrush(resources, "BtnBgBrush", 0xFF, 0xFF, 0xFF, 0xFF);
            SetBrush(resources, "BtnHoverBrush", 0xFF, 0xF0, 0xF4, 0xFA);
            SetBrush(resources, "BtnPressedBrush", 0xFF, 0xE3, 0xE9, 0xF2);
            SetBrush(resources, "BtnBorderBrush", 0xFF, 0xD4, 0xDB, 0xE6);
            SetBrush(resources, "BtnTextBrush", 0xFF, 0x1F, 0x24, 0x30);
        }
        else
        {
            // Neutral charcoal frosted glass (no navy tint) + solid dark-grey cards
            SetBrush(resources, "ShelfBgBrush", 0xAD, 0x1C, 0x1D, 0x20);
            SetBrush(resources, "ShelfBorderBrush", 0x44, 0xFF, 0xFF, 0xFF);
            SetBrush(resources, "CardBgBrush", 0xFF, 0x26, 0x28, 0x2C);
            SetBrush(resources, "CardBorderBrush", 0xFF, 0x3A, 0x3D, 0x44);
            SetBrush(resources, "ThumbBgBrush", 0xFF, 0x18, 0x19, 0x1C);
            SetBrush(resources, "TextPrimaryBrush", 0xFF, 0xF4, 0xF6, 0xF8);
            SetBrush(resources, "TextSecondaryBrush", 0xFF, 0xD4, 0xD8, 0xE0);
            SetBrush(resources, "TextMutedBrush", 0xFF, 0x94, 0x9A, 0xA6);
            SetBrush(resources, "BtnBgBrush", 0xFF, 0x2F, 0x32, 0x38);
            SetBrush(resources, "BtnHoverBrush", 0xFF, 0x3C, 0x40, 0x48);
            SetBrush(resources, "BtnPressedBrush", 0xFF, 0x24, 0x26, 0x2B);
            SetBrush(resources, "BtnBorderBrush", 0xFF, 0x46, 0x4A, 0x52);
            SetBrush(resources, "BtnTextBrush", 0xFF, 0xF0, 0xF2, 0xF5);
        }
    }

    private static void SetBrush(ResourceDictionary resources, string key, byte a, byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(MediaColor.FromArgb(a, r, g, b));
        brush.Freeze();
        resources[key] = brush;
    }
}
