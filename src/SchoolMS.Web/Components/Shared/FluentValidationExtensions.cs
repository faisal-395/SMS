using FluentValidation;

namespace SchoolMS.Web.Components.Shared;

public static class FluentValidationExtensions
{
    /// <summary>Adapter for MudForm's Validation parameter: validates only the property being edited.</summary>
    public static Func<object, string, Task<IEnumerable<string>>> ForMud<T>(this IValidator<T> validator) =>
        async (model, propertyName) =>
        {
            var context = ValidationContext<T>.CreateWithOptions((T)model, o => o.IncludeProperties(propertyName));
            var result = await validator.ValidateAsync(context);
            return result.IsValid ? [] : result.Errors.Select(e => e.ErrorMessage);
        };
}
