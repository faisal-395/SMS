using FluentValidation;
using MudBlazor;
using Severity = MudBlazor.Severity;
using SchoolMS.Application.Common;
using SchoolMS.Licensing;

namespace SchoolMS.Web.Infrastructure;

/// <summary>Runs a UI action and turns known exceptions into friendly snackbars.</summary>
public sealed class UiHelper(ISnackbar snackbar, ILogger<UiHelper> logger)
{
    public async Task<bool> RunAsync(Func<Task> action, string? successMessage = null)
    {
        try
        {
            await action();
            if (successMessage is not null) snackbar.Add(successMessage, Severity.Success);
            return true;
        }
        catch (ValidationException ex)
        {
            snackbar.Add(string.Join(" ", ex.Errors.Select(e => e.ErrorMessage).Distinct()), Severity.Warning);
        }
        catch (BusinessRuleException ex)
        {
            snackbar.Add(ex.Message, Severity.Warning);
        }
        catch (LicenseReadOnlyException ex)
        {
            snackbar.Add(ex.Message, Severity.Error);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unexpected error in UI action");
            snackbar.Add("Something went wrong. The error has been logged.", Severity.Error);
        }
        return false;
    }

    public async Task<T?> RunAsync<T>(Func<Task<T>> action, string? successMessage = null)
    {
        T? result = default;
        await RunAsync(async () => { result = await action(); }, successMessage);
        return result;
    }

    public void Info(string message) => snackbar.Add(message, Severity.Info);
    public void Success(string message) => snackbar.Add(message, Severity.Success);
    public void Warn(string message) => snackbar.Add(message, Severity.Warning);
}
