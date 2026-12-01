using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MiBus.Infrastructure.Persistence.Configurations;

internal static class EntityTypeBuilderExtensions
{
    public const int EnumMaxLength = 20;

    public static PropertyBuilder<TEnum> HasTextEnum<TEntity, TEnum>(
        this EntityTypeBuilder<TEntity> builder,
        Expression<Func<TEntity, TEnum>> property,
        string column)
        where TEntity : class
        where TEnum : struct, Enum
    {
        var table = builder.Metadata.GetTableName()
            ?? throw new InvalidOperationException($"Configure la tabla de {typeof(TEntity).Name} antes de sus enums.");
        var allowed = string.Join(", ", Enum.GetNames<TEnum>().Select(name => $"'{name}'"));

        builder.ToTable(table, t => t.HasCheckConstraint($"ck_{table}_{column}", $"{column} IN ({allowed})"));
        return builder.Property(property)
            .HasColumnName(column)
            .HasConversion<string>()
            .HasMaxLength(EnumMaxLength);
    }
}
