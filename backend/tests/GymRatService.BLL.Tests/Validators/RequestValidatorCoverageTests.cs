using System.Reflection;
using FluentValidation;
using GymRatService.API.Extensions;
using GymRatService.Common.DTOs.Split;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace GymRatService.BLL.Tests.Validators;

public class RequestValidatorCoverageTests
{
    private static readonly HashSet<Type> NamedExceptions =
    [
        typeof(AssignSplitDayRequest),
    ];

    [Fact]
    public void EveryRequestType_HasAValidatorOrANamedException()
    {
        // Arrange
        var services = new ServiceCollection();
        services.AddRequestValidation();

        // Act
        var missing = ComplexActionParameterTypes()
            .Where(type => !NamedExceptions.Contains(type))
            .Where(type => services.All(descriptor => descriptor.ServiceType != typeof(IValidator<>).MakeGenericType(type)))
            .Select(type => type.Name)
            .OrderBy(name => name)
            .ToList();

        // Assert
        Assert.Empty(missing);
    }

    [Fact]
    public void NamedExceptions_AreStillUsedByAnAction()
    {
        // Act
        var used = ComplexActionParameterTypes().ToHashSet();

        // Assert
        Assert.All(NamedExceptions, exception => Assert.Contains(exception, used));
    }

    private static IEnumerable<Type> ComplexActionParameterTypes() =>
        typeof(ValidationExtensions).Assembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false, IsPublic: true } && typeof(ControllerBase).IsAssignableFrom(type))
            .SelectMany(controller => controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(method => !method.IsSpecialName)
            .SelectMany(method => method.GetParameters())
            .Select(parameter => Nullable.GetUnderlyingType(parameter.ParameterType) ?? parameter.ParameterType)
            .Where(type => !IsSimple(type))
            .Distinct();

    private static bool IsSimple(Type type) =>
        type.IsPrimitive
        || type.IsEnum
        || type == typeof(string)
        || type == typeof(Guid)
        || type == typeof(decimal)
        || type == typeof(DateTime)
        || type == typeof(DateTimeOffset)
        || type == typeof(DateOnly)
        || type == typeof(TimeSpan)
        || type == typeof(CancellationToken);
}
