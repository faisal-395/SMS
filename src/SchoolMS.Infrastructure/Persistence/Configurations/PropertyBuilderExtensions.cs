using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SchoolMS.Infrastructure.Persistence.Configurations;

internal static class PropertyBuilderExtensions
{
    /// <summary>Removes the default 500-char limit (maps to text / the explicit column type).</summary>
    public static PropertyBuilder<T> Unbounded<T>(this PropertyBuilder<T> builder)
    {
        builder.Metadata.SetMaxLength(null);
        return builder;
    }
}
