using System.Data.Common;
using GymRatService.Common.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.Localization;
using Npgsql;

namespace GymRatService.API.Middleware;

internal static partial class UnexpectedExceptionHandler
{
    private const int MaxExceptions = 10;

    private const int MaxFrames = 8;

    public static async Task AbortFailedResponseAsync(HttpContext context, RequestDelegate next)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception) when (context.Response.HasStarted)
        {
            // UseExceptionHandler cannot replace a started response and logs its raw exception.
            if (!context.RequestAborted.IsCancellationRequested || exception is not (OperationCanceledException or IOException))
            {
                LogFailure(context, exception);
            }

            context.Abort();
        }
    }

    public static Task WriteAsync(HttpContext context)
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        if (exception is BadHttpRequestException badRequest)
        {
            context.Response.StatusCode = badRequest.StatusCode;
            return Task.CompletedTask;
        }

        LogFailure(context, exception);

        var localizer = context.RequestServices.GetRequiredService<IStringLocalizer<BusinessLogicExceptionMiddleware>>();
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        return context.Response.WriteAsJsonAsync(new
        {
            Code = ErrorCodes.InternalServerError,
            Message = localizer[ErrorCodes.InternalServerError].Value,
            TraceId = context.TraceIdentifier,
        }, context.RequestAborted);
    }

    private static void LogFailure(HttpContext context, Exception? exception)
    {
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(UnexpectedExceptionHandler));
        var chain = Enumerable.Reverse(Flatten(exception)).ToList();

        var database = chain.OfType<DbException>().FirstOrDefault();
        var postgres = chain.OfType<PostgresException>().FirstOrDefault();
        var trace = string.Join(" <- ", chain.Select(item => $"{item.GetType().FullName} at {Frames(item)}"));

        RequestFailed(
            logger, exception?.GetType().FullName, context.TraceIdentifier, database?.SqlState,
            postgres?.ConstraintName, postgres?.TableName, postgres?.ColumnName, trace);
    }

    private static List<Exception> Flatten(Exception? exception)
    {
        var result = new List<Exception>();
        var pending = new Stack<Exception>();
        if (exception is not null)
        {
            pending.Push(exception);
        }

        while (pending.Count > 0 && result.Count < MaxExceptions)
        {
            var current = pending.Pop();
            result.Add(current);
            var inner = current is AggregateException aggregate ? aggregate.InnerExceptions : current.InnerException is null ? [] : [current.InnerException];
            foreach (var item in Enumerable.Reverse(inner))
            {
                pending.Push(item);
            }
        }

        return result;
    }

    private static string Frames(Exception exception) =>
        string.Join('\n', (exception.StackTrace ?? string.Empty).Split('\n').Take(MaxFrames).Select(line => line.Trim()));

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled request exception {ExceptionType} ({TraceId}) SqlState={SqlState} Constraint={Constraint} Table={Table} Column={Column} Trace={StackTrace}")]
    private static partial void RequestFailed(ILogger logger, string? exceptionType, string traceId, string? sqlState, string? constraint, string? table, string? column, string stackTrace);
}
