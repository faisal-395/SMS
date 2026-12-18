using MudBlazor;

namespace SchoolMS.Web.Components.Layout;

public static class AppTheme
{
    private static readonly string[] Fonts = ["Segoe UI", "Roboto", "Helvetica Neue", "Arial", "sans-serif"];

    public static MudTheme Theme { get; } = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#1e5fa8",
            Secondary = "#0f8b8d",
            Tertiary = "#e07a1f",
            AppbarBackground = "#ffffff",
            AppbarText = "#1f2937",
            Background = "#f4f6fa",
            DrawerBackground = "#13294b",
            DrawerText = "rgba(255,255,255,0.85)",
            DrawerIcon = "rgba(255,255,255,0.75)",
            Success = "#2e7d32",
            Warning = "#ed8b00",
            Error = "#c62828",
            TextPrimary = "#1f2937",
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#6ea8fe",
            Secondary = "#4fd1c5",
            Tertiary = "#f6ad55",
            Background = "#111827",
            Surface = "#1f2937",
            AppbarBackground = "#1f2937",
            DrawerBackground = "#0b1220",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography { FontFamily = Fonts },
            H1 = new H1Typography { FontFamily = Fonts },
            H2 = new H2Typography { FontFamily = Fonts },
            H3 = new H3Typography { FontFamily = Fonts },
            H4 = new H4Typography { FontFamily = Fonts, FontWeight = "600" },
            H5 = new H5Typography { FontFamily = Fonts, FontWeight = "600" },
            H6 = new H6Typography { FontFamily = Fonts, FontWeight = "600" },
            Button = new ButtonTypography { FontFamily = Fonts, TextTransform = "none", FontWeight = "600" },
        },
        LayoutProperties = new LayoutProperties { DefaultBorderRadius = "8px", DrawerWidthLeft = "260px" },
    };
}
