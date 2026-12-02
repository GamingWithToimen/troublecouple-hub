using System.Data.Common;
using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TroubleCouple.Application.Abstractions;
using TroubleCouple.Domain.Users;

namespace TroubleCouple.Infrastructure.Persistence.Interceptors;

/// <summary>Tells open browsers about new notifications once they are really stored: after the save, or after the commit.</summary>
public sealed class NotificationPushInterceptor(ILiveNotifier notifier) : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private readonly ConditionalWeakTable<DbContext, object> _pending = [];

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && context.ChangeTracker.Entries<Notification>().Any(e => e.State == EntityState.Added))
        {
            _pending.AddOrUpdate(context, this);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { Database.CurrentTransaction: null } context)
        {
            await PushAsync(context);
        }

        return result;
    }

    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default) =>
        eventData.Context is { } context ? PushAsync(context) : Task.CompletedTask;

    // The data is stored; a browser that hears nothing refetches on its own.
    private Task PushAsync(DbContext context) => _pending.Remove(context) ? notifier.NotificationAsync(CancellationToken.None) : Task.CompletedTask;
}
