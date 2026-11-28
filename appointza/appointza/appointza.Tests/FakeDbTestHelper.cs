using System.Data;
using System.Data.Common;
using appointza.Models;
using appointza.Utils;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Npgsql;

namespace appointza.Tests;

internal sealed class FakeDb : IDb
{
    private readonly Queue<DataTable> _queryResults = new();
    private readonly Queue<int> _nonQueryResults = new();

    public List<DbCommand> ExecutedCommands { get; } = new();

    public void EnqueueQueryResult(DataTable table) => _queryResults.Enqueue(table);

    public void EnqueueNonQueryResult(int affectedRows) => _nonQueryResults.Enqueue(affectedRows);

    public Task Connect() => Task.CompletedTask;

    public Task Close() => Task.CompletedTask;

    public Task BeginTransaction() => Task.CompletedTask;

    public Task CommitTransaction() => Task.CompletedTask;

    public Task RollbackTransaction() => Task.CompletedTask;

    public DbCommand GetCommand(string query) => new NpgsqlCommand(query);

    public DbCommand GetCommand() => new NpgsqlCommand();

    public DbParameter AddParameter(DbCommand command, string parameterName, DbTypes.Types type)
    {
        var param = command.CreateParameter();
        param.ParameterName = parameterName;
        command.Parameters.Add(param);
        return param;
    }

    public Task<DbDataReader> Execute(DbCommand command)
    {
        ExecutedCommands.Add(command);
        var table = _queryResults.Count > 0 ? _queryResults.Dequeue() : new DataTable();
        return Task.FromResult<DbDataReader>(table.CreateDataReader());
    }

    public Task<int> ExecuteNonQuery(DbCommand command)
    {
        ExecutedCommands.Add(command);
        var affected = _nonQueryResults.Count > 0 ? _nonQueryResults.Dequeue() : 1;
        return Task.FromResult(affected);
    }

    public void Dispose()
    {
    }
}

internal static class TestContextFactory
{
    public static Mock<IDbProvider> CreateDbProvider(FakeDb db)
    {
        var provider = new Mock<IDbProvider>();
        provider.Setup(p => p.GetDb(It.IsAny<string?>())).ReturnsAsync(db);
        return provider;
    }

    public static (RequestState State, DefaultHttpContext HttpContext) CreateRequestState(
        UsersContext? userContext = null,
        string baseUrl = "https://appointza.com")
    {
        var httpContext = new DefaultHttpContext();
        if (userContext != null)
        {
            httpContext.Items["usercontext"] = userContext;
        }

        var accessor = new HttpContextAccessor { HttpContext = httpContext };
        var env = Options.Create(new ApplicationEnvironment { baseUrl = baseUrl });
        var state = new RequestState(accessor, env, NullLogger<RequestState>.Instance);
        return (state, httpContext);
    }
}
