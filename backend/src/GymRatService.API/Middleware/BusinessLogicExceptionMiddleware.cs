using System.Globalization;
using FluentValidation;
using GymRatService.Common.Errors;
using GymRatService.Repository.Extensions;
using GymRatService.Service.Exceptions;
using Microsoft.Extensions.Localization;

namespace GymRatService.API.Middleware;

public class BusinessLogicExceptionMiddleware(
    RequestDelegate next,
    IStringLocalizer<BusinessLogicExceptionMiddleware> localizer)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (BusinessLogicException exception)
        {
            if (exception is RateLimitedException rateLimited)
            {
                var retryAfterSeconds = Math.Max(1, (long)Math.Ceiling(rateLimited.RetryAfter.TotalSeconds));

                context.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
            }

            var exerciseId = (exception as ArchivedCustomExerciseNameException)?.ExerciseId;

            await WriteBadRequestAsync(context, new ErrorResponse(exception.Code, localizer[exception.Code, [.. exception.Arguments]], null, exerciseId));
        }
        catch (ValidationException exception)
        {
            var errors = exception.Errors
                .Select(error => new ValidationError(error.PropertyName, error.ErrorMessage))
                .ToList();

            await WriteBadRequestAsync(context, new ErrorResponse(ErrorCodes.InvalidRequest, localizer[ErrorCodes.InvalidRequest], errors));
        }
        catch (Exception exception) when (exception.IsUnstorableText() && !context.Response.HasStarted)
        {
            await WriteBadRequestAsync(context, new ErrorResponse(ErrorCodes.InvalidRequest, localizer[ErrorCodes.InvalidRequest], null));
        }
    }

    private static async Task WriteBadRequestAsync(HttpContext context, ErrorResponse response)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;

        await context.Response.WriteAsJsonAsync(response);
    }
}
