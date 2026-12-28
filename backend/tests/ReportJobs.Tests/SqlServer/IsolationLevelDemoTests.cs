using System.Data;
using Microsoft.Data.SqlClient;
using ReportJobs.Api.Models.Entities;
using Xunit;

namespace ReportJobs.Tests.SqlServer;

// Demonstrates one concrete difference between SQL Server's READ COMMITTED (the default) and
// REPEATABLE READ isolation levels: a "non-repeatable read" - re-reading the same row twice
// inside one transaction and getting two different values, because a second transaction changed
// it in between. The scenario is deliberately NOT the classic "lost update" race (two concurrent
// read-then-write cycles) - that one depends on SQL Server's locking/lock-conversion behavior,
// which can resolve as a genuine deadlock rather than a clean "isolation level prevents it" story,
// and asserting a specific outcome there without controlling for that would be a guess dressed up
// as a test. This scenario has one, unambiguous, documented answer for each isolation level.
public class IsolationLevelDemoTests : SqlServerTestDatabase
{
    private int _saleId;

    private async Task InitializeSaleAsync()
    {
        var sale = new Sale { ProductName = "IsolationDemoProduct", Amount = 100m, SoldAtUtc = DateTime.UtcNow };
        Db.Sales.Add(sale);
        await Db.SaveChangesAsync();
        _saleId = sale.Id;
    }

    [Fact]
    public async Task ReadCommitted_SeesTheConcurrentUpdateMidTransaction()
    {
        await InitializeSaleAsync();
        var (firstRead, secondRead, concurrentUpdateWasBlocked) = await RunDemoAsync(IsolationLevel.ReadCommitted);

        Assert.Equal(100m, firstRead);
        Assert.Equal(150m, secondRead); // changed mid-transaction - a real non-repeatable read
        Assert.False(concurrentUpdateWasBlocked); // the other transaction's UPDATE wasn't blocked by our read
    }

    [Fact]
    public async Task RepeatableRead_BlocksTheConcurrentUpdateUntilWeCommit()
    {
        await InitializeSaleAsync();
        var (firstRead, secondRead, concurrentUpdateWasBlocked) = await RunDemoAsync(IsolationLevel.RepeatableRead);

        Assert.Equal(100m, firstRead);
        Assert.Equal(100m, secondRead); // unchanged - nothing could modify a row we'd already read
        Assert.True(concurrentUpdateWasBlocked); // proven by timing, not assumed
    }

    private async Task<(decimal firstRead, decimal secondRead, bool concurrentUpdateWasBlocked)> RunDemoAsync(IsolationLevel isolationLevel)
    {
        await using var ourConnection = new SqlConnection(ConnectionString);
        await ourConnection.OpenAsync();
        await using var ourTransaction = (SqlTransaction)await ourConnection.BeginTransactionAsync(isolationLevel);

        var firstRead = await ReadAmountAsync(ourConnection, ourTransaction, _saleId);

        // A second, fully independent connection/transaction - simulating another request hitting
        // the same row while ours is still open.
        var concurrentUpdateTask = Task.Run(async () =>
        {
            await using var otherConnection = new SqlConnection(ConnectionString);
            await otherConnection.OpenAsync();
            await using var command = otherConnection.CreateCommand();
            command.CommandText = "UPDATE Sales SET Amount = 150 WHERE Id = @id";
            command.Parameters.AddWithValue("@id", _saleId);
            await command.ExecuteNonQueryAsync();
        });

        // Not a fixed sleep-and-hope - this is the actual proof of blocking: if the concurrent
        // update is going to be blocked by our open transaction, it genuinely cannot finish before
        // we commit, no matter how long we wait short of that commit.
        var concurrentUpdateWasBlocked = await Task.WhenAny(concurrentUpdateTask, Task.Delay(TimeSpan.FromSeconds(2))) != concurrentUpdateTask;

        var secondRead = await ReadAmountAsync(ourConnection, ourTransaction, _saleId);
        await ourTransaction.CommitAsync();

        await concurrentUpdateTask; // let it finish now that our locks are released

        return (firstRead, secondRead, concurrentUpdateWasBlocked);
    }

    private static async Task<decimal> ReadAmountAsync(SqlConnection connection, SqlTransaction transaction, int saleId)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT Amount FROM Sales WHERE Id = @id";
        command.Parameters.AddWithValue("@id", saleId);
        return (decimal)(await command.ExecuteScalarAsync())!;
    }
}
