using System.Data.Common;
using GymRatService.Common.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.Localization;
using Npgsql;

namespace GymRatService.API.Middleware;

internal static partial class UnexpectedExceptionHandler
{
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
        var chain = new List<Exception>();
        for (var current = exception; current is not null && chain.Count < 10; current = current.InnerException)
        {
            chain.Add(current);
        }

        var database = chain.OfType<DbException>().FirstOrDefault();
        var trace = string.Join(" <- ", chain.Select(item => $"{item.GetType().FullName} at {item.StackTrace}"));
        var constraint = chain.OfType<PostgresException>().Select(item => item.ConstraintName).FirstOrDefault(name => name is not null);

        RequestFailed(logger, exception?.GetType().FullName, context.TraceIdentifier, database?.SqlState, constraint, trace);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled request exception {ExceptionType} ({TraceId}) SqlState={SqlState} Constraint={Constraint} Trace={StackTrace}")]
    private static partial void RequestFailed(ILogger logger, string? exceptionType, string traceId, string? sqlState, string? constraint, string stackTrace);
}
