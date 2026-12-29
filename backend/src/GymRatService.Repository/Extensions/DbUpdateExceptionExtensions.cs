using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GymRatService.Repository.Extensions;

public static class DbUpdateExceptionExtensions
{
    public static bool IsUniqueViolation(this DbUpdateException exception)
    {
        return exception.InnerException switch
        {
            PostgresException postgresException => postgresException.SqlState == PostgresErrorCodes.UniqueViolation,
            { } inner => inner.Message.Contains("UNIQUE constraint failed", StringComparison.Ordinal),
            _ => false,
        };
    }

    public static bool IsForeignKeyViolation(this DbUpdateException exception)
    {
        return exception.InnerException switch
        {
            PostgresException postgresException => postgresException.SqlState == PostgresErrorCodes.ForeignKeyViolation,
            { } inner => inner.Message.Contains("FOREIGN KEY constraint failed", StringComparison.Ordinal),
            _ => false,
        };
    }

    public static bool IsUnstorableText(this Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.CharacterNotInRepertoire })
            {
                return true;
            }
        }

        return false;
    }
}
