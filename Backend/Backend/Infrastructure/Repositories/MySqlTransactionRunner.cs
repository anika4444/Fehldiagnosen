using Backend.Application.Common.Results;
using Backend.Application.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Backend.Infrastructure.Repositories
{
    // Alle Repositories und der Identity-UserStore nutzen denselben scoped MySqlDbContext,
    // daher deckt die Transaktion hier jeden SaveChanges-Aufruf innerhalb von operation ab.
    public class MySqlTransactionRunner : ITransactionRunner
    {
        private readonly MySqlDbContext _context;

        public MySqlTransactionRunner(MySqlDbContext context)
        {
            _context = context;
        }

        public async Task<TResult> RunAsync<TResult>(Func<Task<TResult>> operation) where TResult : ServiceResult
        {
            // Über die Execution Strategy, damit es auch mit einer Retry-Strategie funktioniert
            var strategy = _context.Database.CreateExecutionStrategy();

            return await strategy.ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();

                var result = await operation();

                if (result.IsSuccess)
                {
                    await transaction.CommitAsync();
                }
                else
                {
                    await transaction.RollbackAsync();
                }

                return result;
            });
        }
    }
}
