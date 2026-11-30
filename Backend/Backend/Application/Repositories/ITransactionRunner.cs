using Backend.Application.Common.Results;

namespace Backend.Application.Repositories
{
    // Führt mehrere Speicherschritte als eine Datenbank-Transaktion aus.
    // Commit nur, wenn das Ergebnis erfolgreich ist; bei Fehlerergebnis oder Exception wird alles zurückgerollt.
    public interface ITransactionRunner
    {
        Task<TResult> RunAsync<TResult>(Func<Task<TResult>> operation) where TResult : ServiceResult;
    }
}
