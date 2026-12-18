using MudBlazor;

namespace SchoolMS.Web.Components.Shared;

public static class DialogExtensions
{
    public static readonly DialogOptions Small = new() { MaxWidth = MaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
    public static readonly DialogOptions Medium = new() { MaxWidth = MaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true };
    public static readonly DialogOptions Large = new() { MaxWidth = MaxWidth.Large, FullWidth = true, CloseOnEscapeKey = true };

    public static async Task<bool> ConfirmAsync(this IDialogService dialogs, string title, string message, string yes = "Yes", bool danger = false)
    {
        var result = await dialogs.ShowMessageBoxAsync(title, message, yesText: yes, cancelText: "Cancel",
            options: new DialogOptions { MaxWidth = MaxWidth.ExtraSmall, FullWidth = true });
        return result == true;
    }

    /// <summary>Shows a dialog and returns true when it closed with OK.</summary>
    public static async Task<bool> OpenAsync<TDialog>(this IDialogService dialogs, string title, DialogParameters<TDialog>? parameters = null, DialogOptions? options = null)
        where TDialog : Microsoft.AspNetCore.Components.IComponent
    {
        var dialog = await dialogs.ShowAsync<TDialog>(title, parameters ?? [], options ?? Small);
        var result = await dialog.Result;
        return result is { Canceled: false };
    }
}
