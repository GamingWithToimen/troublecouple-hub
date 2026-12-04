using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using TroubleCouple.Application.Abstractions;

namespace TroubleCouple.Infrastructure.Persistence;

/// <inheritdoc cref="IWorkspaceWipe"/>
/// <remarks>
/// The table list and the seeded rows come from the EF model, so a table added later is wiped too and its seed data
/// comes back without changing this class.
/// </remarks>
public sealed class WorkspaceWipe(AppDbContext db) : IWorkspaceWipe
{
    private static readonly HashSet<string> Kept = ["data_protection_keys", "__EFMigrationsHistory"];

    public async Task WipeAsync(CancellationToken cancellationToken)
    {
        // The runtime model drops seed data; the design-time model keeps it.
        var model = db.GetService<IDesignTimeModel>().Model;
        var tables = model.GetEntityTypes()
            .Where(e => e.GetTableName() is { } table && !Kept.Contains(table))
            .Select(e => Quote(e.GetSchema(), e.GetTableName()!))
            .Distinct()
            .ToList();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
#pragma warning disable EF1002 // Table names come from the model, never from input.
        await db.Database.ExecuteSqlRawAsync($"TRUNCATE {string.Join(", ", tables)} RESTART IDENTITY CASCADE", cancellationToken);
#pragma warning restore EF1002

        foreach (var entity in model.GetEntityTypes().Where(e => e.GetTableName() is { } t && !Kept.Contains(t)))
        {
            foreach (var row in entity.GetSeedData())
            {
                await InsertAsync(entity, row, cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    private async Task InsertAsync(IEntityType entity, IDictionary<string, object?> row, CancellationToken cancellationToken)
    {
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        var columns = new List<string>();
        var values = new List<string>();
        var parameters = new List<object?>();
        foreach (var property in entity.GetProperties())
        {
            if (!row.TryGetValue(property.Name, out var value) || property.GetColumnName(table) is not { } column)
            {
                continue;
            }

            var converter = property.GetTypeMapping().Converter;
            parameters.Add(converter is null || value is null ? value : converter.ConvertToProvider(value));
            columns.Add($"\"{column}\"");
            values.Add($"{{{parameters.Count - 1}}}::{property.GetColumnType()}");
        }

#pragma warning disable EF1002 // Column names come from the model; values are parameters.
        await db.Database.ExecuteSqlRawAsync(
            $"INSERT INTO {Quote(entity.GetSchema(), entity.GetTableName()!)} ({string.Join(", ", columns)}) VALUES ({string.Join(", ", values)})",
            parameters.Select(p => p ?? DBNull.Value),
            cancellationToken);
#pragma warning restore EF1002
    }

    private static string Quote(string? schema, string table) => schema is null ? $"\"{table}\"" : $"\"{schema}\".\"{table}\"";
}
